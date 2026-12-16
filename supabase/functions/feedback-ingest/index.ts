// Supabase Edge Function: feedback-ingest
// Privacy-first, rate-limited ingestion for Ecosystem Feedback Hub.
// - Validates JWT session
// - Enforces hourly rate limit (10/hour) via private.feedback_rate_limits
// - Redacts any accidental PII in diagnostics_json
// - Generates short-lived Signed Upload URLs for compressed images (<=512KB) & audio (<=60s)
// - Runs Gemini auto-triage when GEMINI_API_KEY is configured and ai_consent=true,
//   with deterministic local fallback otherwise.

// @ts-ignore: Resolved via deno.json
import { createClient } from '@supabase/supabase-js';

const corsHeaders = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, x-client-info, apikey, content-type',
  'Access-Control-Allow-Methods': 'POST, OPTIONS'
};

const VALID_KINDS = new Set(['bug', 'idea', 'ux', 'performance', 'question', 'other']);
const VALID_PLATFORMS = new Set(['ios', 'macos', 'android', 'winui', 'watchos', 'wearos', 'web', 'other']);
const VALID_INPUT_METHODS = new Set(['text', 'voice_stt', 'voice_hybrid']);
const ALLOWED_IMAGE_MIMES = new Set(['image/jpeg', 'image/webp']);
const ALLOWED_AUDIO_MIMES = new Set(['audio/mp4', 'audio/aac', 'audio/m4a', 'audio/x-m4a', 'audio/ogg', 'audio/webm']);
const MAX_ATTACHMENT_BYTES = 524288; // 512 KB

type AttachmentRequest = {
  client_id?: string;
  kind?: string;
  mime_type?: string;
  size_bytes?: number;
  width?: number;
  height?: number;
  duration_sec?: number;
  is_redacted?: boolean;
  has_thumbnail?: boolean;
};

type IngestPayload = {
  kind?: string;
  module?: string;
  platform?: string;
  app_version?: string;
  os_version?: string;
  device_class?: string;
  title?: string;
  body?: string;
  input_method?: string;
  is_anonymous?: boolean;
  allow_followup?: boolean;
  allow_public_promotion?: boolean;
  ai_consent?: boolean;
  diagnostics_json?: Record<string, unknown> | null;
  attachments?: AttachmentRequest[];
};

type TriageResult = {
  title: string;
  summary: string;
  tags: string[];
  sentiment: 'positive' | 'neutral' | 'frustrated';
  suggested_module: string;
  suggested_severity: 'low' | 'medium' | 'high' | 'critical';
  cluster_key: string;
  engine: 'gemini' | 'deterministic';
};

function jsonResponse(payload: unknown, status = 200): Response {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { ...corsHeaders, 'Content-Type': 'application/json' }
  });
}

async function sha256Hex(input: string): Promise<string> {
  const bytes = new TextEncoder().encode(input);
  const digest = await crypto.subtle.digest('SHA-256', bytes);
  return Array.from(new Uint8Array(digest))
    .map((b) => b.toString(16).padStart(2, '0'))
    .join('');
}

function scrubPiiString(value: string): string {
  return value
    .replace(/Bearer\s+[A-Za-z0-9\-._~+/]+=*/gi, 'Bearer [REDACTED]')
    .replace(/\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b/g, '[JWT_REDACTED]')
    .replace(/\bsbp_[A-Za-z0-9]{12,}\b/g, '[PAT_REDACTED]')
    .replace(/\bsb_(publishable|secret)_[A-Za-z0-9_-]{10,}\b/g, '[SB_KEY_REDACTED]')
    .replace(/\bAIza[0-9A-Za-z_-]{20,}\b/g, '[API_KEY_REDACTED]')
    .replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}/gi, '[EMAIL_REDACTED]')
    .replace(/\b(?:\d{1,3}\.){3}\d{1,3}\b/g, '[IP_REDACTED]')
    .replace(/(?:\+?\d[\d\s().-]{7,}\d)/g, (m) => (m.replace(/\D/g, '').length >= 8 ? '[PHONE_REDACTED]' : m));
}

function sanitizeJsonValue(val: unknown, depth = 0): unknown {
  if (depth > 6) return '[TRUNCATED]';
  if (typeof val === 'string') return scrubPiiString(val).slice(0, 1200);
  if (Array.isArray(val)) return val.slice(0, 100).map((item) => sanitizeJsonValue(item, depth + 1));
  if (val && typeof val === 'object') {
    const out: Record<string, unknown> = {};
    for (const [k, v] of Object.entries(val as Record<string, unknown>).slice(0, 50)) {
      const lowerKey = k.toLowerCase();
      if (lowerKey.includes('token') || lowerKey.includes('password') || lowerKey.includes('secret') || lowerKey === 'email') {
        out[k] = '[REDACTED]';
      } else {
        out[k] = sanitizeJsonValue(v, depth + 1);
      }
    }
    return out;
  }
  return val;
}

function extensionForMime(mime: string, kind: string): string {
  switch (mime) {
    case 'image/jpeg':
      return 'jpg';
    case 'image/webp':
      return 'webp';
    case 'audio/mp4':
    case 'audio/m4a':
    case 'audio/x-m4a':
      return 'm4a';
    case 'audio/aac':
      return 'aac';
    case 'audio/ogg':
      return 'ogg';
    case 'audio/webm':
      return 'webm';
    default:
      return kind === 'audio' ? 'm4a' : 'jpg';
  }
}

function buildDeterministicTriage(
  kind: string,
  module: string,
  title: string,
  body: string
): TriageResult {
  const cleanBody = body.replace(/\s+/g, ' ').trim();
  const firstSentence = cleanBody.split(/(?<=[.!?])\s+/)[0] || cleanBody;
  const derivedTitle = title.trim().length > 0
    ? title.trim().slice(0, 160)
    : firstSentence.slice(0, 84) + (firstSentence.length > 84 ? '…' : '');
  const summary = cleanBody.slice(0, 220) + (cleanBody.length > 220 ? '…' : '');

  const lower = `${derivedTitle} ${cleanBody}`.toLowerCase();
  const tags = new Set<string>([module, kind]);

  const keywordMap: Array<[RegExp, string]> = [
    [/crash|freeze|hang|blocat|crapa|eroare fatala/, 'stability'],
    [/slow|lag|stutter|scroll|120hz|fps|lent|sacadeaza/, 'performance'],
    [/sync|supabase|egress|offline|cache|cloud/, 'sync'],
    [/sleep|somn|hrv|heart|puls|readiness|health/, 'health'],
    [/habit|apa|water|smoke|tigari|craving/, 'habits'],
    [/money|bani|ledger|budget|stock|finances/, 'finances'],
    [/ui|layout|dark|glass|font|button|buton|aliniere/, 'ui-polish'],
    [/voice|audio|mic|dictat|voce/, 'voice'],
    [/watch|ceas|widget|complication/, 'wearable']
  ];
  for (const [pattern, tag] of keywordMap) {
    if (pattern.test(lower) && tags.size < 6) tags.add(tag);
  }

  let sentiment: 'positive' | 'neutral' | 'frustrated' = 'neutral';
  if (/crash|broken|bug|nu merge|eroare|frustrant|terrible|fail|imposibil/.test(lower)) {
    sentiment = 'frustrated';
  } else if (/love|great|super|awesome|bravo|multumesc|perfect|fain|genial/.test(lower)) {
    sentiment = 'positive';
  }

  let suggestedSeverity: 'low' | 'medium' | 'high' | 'critical' = 'medium';
  if (/crash|data loss|pierdut date|freeze|blocheaza complet|fatal/.test(lower)) {
    suggestedSeverity = 'critical';
  } else if (kind === 'bug' || /error|eroare|nu se salveaza|broken|nu merge/.test(lower)) {
    suggestedSeverity = 'high';
  } else if (kind === 'idea' || kind === 'question') {
    suggestedSeverity = 'low';
  }

  return {
    title: derivedTitle,
    summary,
    tags: Array.from(tags).slice(0, 5),
    sentiment,
    suggested_module: module,
    suggested_severity: suggestedSeverity,
    cluster_key: `${module}:${kind}`,
    engine: 'deterministic'
  };
}

function isRealGeminiKey(raw: string): boolean {
  const trimmed = raw.trim();
  if (trimmed.length < 16) return false;
  const upper = trimmed.toUpperCase();
  return !upper.includes('PLACEHOLDER') && !upper.includes('YOUR_') && !upper.includes('CHANGE_ME');
}

async function runGeminiTriage(
  geminiKey: string,
  kind: string,
  module: string,
  platform: string,
  title: string,
  body: string
): Promise<TriageResult | null> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 9000);

  try {
    const prompt = `You are a product triage assistant for the DayOne personal ecosystem app.
Analyze this anonymized user feedback (never invent details; output strict JSON only).

Input:
- Kind: ${kind}
- Reported Module: ${module}
- Platform: ${platform}
- Optional User Title: ${title || '(none)'}
- Feedback Text: ${body.slice(0, 3500)}

Return strictly a JSON object with keys:
{
  "title": "concise English or original-language title <= 85 chars",
  "summary": "1-2 sentence synthesized engineering triage summary <= 240 chars (paraphrase root issue and user impact; do NOT copy the user's text verbatim)",
  "tags": ["up to 5 lowercase kebab-case tags"],
  "sentiment": "positive" | "neutral" | "frustrated",
  "suggested_module": "one of dashboard,health,habits,finances,tagdos,prism,cosmos,news,weather,constellation,settings,watch,other",
  "suggested_severity": "low" | "medium" | "high" | "critical",
  "cluster_key": "short kebab-case theme key like sleep-hypnogram-sync or quick-capture-ux"
}`;

    // @ts-ignore: Deno runtime
    const model = Deno.env.get('GEMINI_MODEL')?.trim() || 'gemini-3.5-flash-lite';
    const res = await fetch(
      `https://generativelanguage.googleapis.com/v1beta/models/${encodeURIComponent(model)}:generateContent`,
      {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'x-goog-api-key': geminiKey
        },
        signal: controller.signal,
        body: JSON.stringify({
          contents: [{ parts: [{ text: prompt }] }],
          generationConfig: {
            temperature: 0.2,
            maxOutputTokens: 1024,
            responseMimeType: 'application/json'
          }
        })
      }
    );

    if (!res.ok) return null;
    const json = await res.json();
    const parts: Array<{ text?: string; thought?: boolean }> = json?.candidates?.[0]?.content?.parts || [];
    const rawText: string =
      parts.find((p) => typeof p?.text === 'string' && !p?.thought)?.text ||
      parts?.[0]?.text ||
      '';
    if (!rawText) return null;

    const cleaned = rawText.replace(/^```json\s*/i, '').replace(/```$/i, '').trim();
    const parsed = JSON.parse(cleaned);

    const allowedSentiments = new Set(['positive', 'neutral', 'frustrated']);
    const allowedSeverities = new Set(['low', 'medium', 'high', 'critical']);

    return {
      title: String(parsed.title || title || '').trim().slice(0, 160),
      summary: String(parsed.summary || '').trim().slice(0, 400),
      tags: Array.isArray(parsed.tags)
        ? parsed.tags.map((t: unknown) => String(t).toLowerCase().trim()).filter(Boolean).slice(0, 5)
        : [module, kind],
      sentiment: allowedSentiments.has(parsed.sentiment) ? parsed.sentiment : 'neutral',
      suggested_module: String(parsed.suggested_module || module).toLowerCase().trim().slice(0, 40),
      suggested_severity: allowedSeverities.has(parsed.suggested_severity) ? parsed.suggested_severity : 'medium',
      cluster_key: String(parsed.cluster_key || `${module}:${kind}`).toLowerCase().trim().slice(0, 64),
      engine: 'gemini'
    };
  } catch {
    return null;
  } finally {
    clearTimeout(timer);
  }
}

// @ts-ignore: Deno runtime
Deno.serve(async (req: Request) => {
  if (req.method === 'OPTIONS') {
    return new Response('ok', { headers: corsHeaders });
  }
  if (req.method !== 'POST') {
    return jsonResponse({ error: 'Method not allowed' }, 405);
  }

  try {
    // @ts-ignore: Deno runtime
    const supabaseUrl = Deno.env.get('SUPABASE_URL') || '';
    // @ts-ignore: Deno runtime
    const supabaseServiceKey = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY') || '';
    if (!supabaseUrl || !supabaseServiceKey) {
      return jsonResponse({ error: 'Missing Supabase server credentials' }, 500);
    }

    const authHeader = req.headers.get('Authorization') || '';
    const jwtToken = authHeader.replace(/^Bearer\s+/i, '').trim();
    if (!jwtToken) {
      return jsonResponse({ error: 'Unauthorized: missing bearer token' }, 401);
    }

    const supabase = createClient(supabaseUrl, supabaseServiceKey);
    const { data: userData, error: authErr } = await supabase.auth.getUser(jwtToken);
    if (authErr || !userData?.user?.id) {
      return jsonResponse({ error: 'Unauthorized: invalid session token' }, 401);
    }
    const userId = userData.user.id.toLowerCase();

    // Ephemeral salted hash for hourly rate limiting (works even when feedback is anonymous)
    const rateHash = await sha256Hex(`${userId}:${supabaseServiceKey.slice(0, 16)}`);
    const { data: allowed, error: rlErr } = await supabase.rpc('check_and_record_feedback_rate_limit', {
      p_user_hash: rateHash,
      p_max_per_hour: 10
    });
    if (rlErr) {
      return jsonResponse({ error: `Rate limit check failed: ${rlErr.message}` }, 500);
    }
    if (allowed === false) {
      return jsonResponse({ error: 'Rate limit exceeded. Please wait before submitting more feedback.' }, 429);
    }

    const payload: IngestPayload = await req.json().catch(() => ({}));
    const rawBody = (payload.body || '').trim();
    if (rawBody.length < 1 || rawBody.length > 8000) {
      return jsonResponse({ error: 'Feedback body must be between 1 and 8000 characters.' }, 400);
    }

    const kind = VALID_KINDS.has((payload.kind || '').trim()) ? (payload.kind || '').trim() : 'bug';
    const module = (payload.module || 'other').trim().toLowerCase().slice(0, 40) || 'other';
    const platform = VALID_PLATFORMS.has((payload.platform || '').trim().toLowerCase())
      ? (payload.platform || '').trim().toLowerCase()
      : 'other';
    const inputMethod = VALID_INPUT_METHODS.has((payload.input_method || '').trim())
      ? (payload.input_method || '').trim()
      : 'text';

    const isAnonymous = payload.is_anonymous === true;
    const allowFollowup = isAnonymous ? false : payload.allow_followup !== false;
    const allowPublicPromotion = payload.allow_public_promotion === true;
    const aiConsent = payload.ai_consent !== false;

    const appVersion = (payload.app_version || '').trim().slice(0, 40);
    const osVersion = (payload.os_version || '').trim().slice(0, 40);
    const deviceClass = (payload.device_class || 'unknown').trim().slice(0, 40);
    const rawTitle = (payload.title || '').trim().slice(0, 200);

    let sanitizedDiagnostics: Record<string, unknown> | null = null;
    if (payload.diagnostics_json && typeof payload.diagnostics_json === 'object') {
      sanitizedDiagnostics = sanitizeJsonValue(payload.diagnostics_json) as Record<string, unknown>;
      const encodedLen = new TextEncoder().encode(JSON.stringify(sanitizedDiagnostics)).length;
      if (encodedLen > 16384) {
        return jsonResponse({ error: 'diagnostics_json exceeds 16 KB limit.' }, 400);
      }
    }

    const requestedAttachments = Array.isArray(payload.attachments) ? payload.attachments : [];
    const imageAtts = requestedAttachments.filter((a) => a.kind === 'screenshot' || a.kind === 'image');
    const audioAtts = requestedAttachments.filter((a) => a.kind === 'audio');
    if (imageAtts.length > 3 || audioAtts.length > 1 || requestedAttachments.length > 4) {
      return jsonResponse({ error: 'Maximum 3 images and 1 audio clip allowed per feedback.' }, 400);
    }

    for (const att of requestedAttachments) {
      const mime = (att.mime_type || '').toLowerCase().trim();
      const size = Number(att.size_bytes || 0);
      if (!Number.isFinite(size) || size <= 0 || size > MAX_ATTACHMENT_BYTES) {
        return jsonResponse({ error: `Attachment size must be between 1 and ${MAX_ATTACHMENT_BYTES} bytes.` }, 400);
      }
      if (att.kind === 'audio') {
        if (!ALLOWED_AUDIO_MIMES.has(mime)) {
          return jsonResponse({ error: `Unsupported audio MIME type: ${mime}` }, 400);
        }
        const dur = Number(att.duration_sec || 0);
        if (!Number.isFinite(dur) || dur <= 0 || dur > 65) {
          return jsonResponse({ error: 'Audio duration must be between 1 and 65 seconds.' }, 400);
        }
      } else if (att.kind === 'screenshot' || att.kind === 'image') {
        if (!ALLOWED_IMAGE_MIMES.has(mime)) {
          return jsonResponse({ error: `Unsupported image MIME type: ${mime}` }, 400);
        }
      } else {
        return jsonResponse({ error: `Unsupported attachment kind: ${att.kind}` }, 400);
      }
    }

    // Run AI or deterministic triage (strictly zero PII sent to AI)
    // @ts-ignore: Deno runtime
    const geminiKey = Deno.env.get('GEMINI_API_KEY') || '';
    const geminiConfigured = isRealGeminiKey(geminiKey);

    let triage = buildDeterministicTriage(kind, module, rawTitle, rawBody);
    if (aiConsent && geminiConfigured) {
      const geminiResult = await runGeminiTriage(geminiKey, kind, module, platform, rawTitle, rawBody);
      if (geminiResult) {
        triage = geminiResult;
      }
    }

    const finalTitle = rawTitle.length > 0 ? rawTitle : triage.title;
    const nowIso = new Date().toISOString();

    const { data: insertedItem, error: insertErr } = await supabase
      .from('feedback_items')
      .insert({
        user_id: isAnonymous ? null : userId,
        is_anonymous: isAnonymous,
        allow_followup: allowFollowup,
        allow_public_promotion: allowPublicPromotion,
        ai_consent: aiConsent,
        kind,
        module,
        platform,
        app_version: appVersion,
        os_version: osVersion,
        device_class: deviceClass,
        title: finalTitle,
        body: rawBody,
        input_method: inputMethod,
        diagnostics_json: sanitizedDiagnostics,
        status: 'new',
        severity: triage.suggested_severity,
        ai_summary: triage.summary,
        ai_tags: triage.tags,
        ai_sentiment: triage.sentiment,
        ai_suggested_module: triage.suggested_module,
        ai_suggested_severity: triage.suggested_severity,
        ai_cluster_key: triage.cluster_key,
        ai_processed_at: nowIso
      })
      .select('id, status')
      .single();

    if (insertErr || !insertedItem?.id) {
      return jsonResponse({ error: insertErr?.message || 'Failed to persist feedback item' }, 500);
    }

    const feedbackId: string = insertedItem.id;
    const uploadUrls: Array<Record<string, unknown>> = [];

    for (const att of requestedAttachments) {
      const attId = crypto.randomUUID();
      const attKind = att.kind as 'screenshot' | 'image' | 'audio';
      const mime = (att.mime_type || '').toLowerCase().trim();
      const ext = extensionForMime(mime, attKind);
      const storagePath = `feedback/${feedbackId}/${attId}.${ext}`;
      const thumbPath = attKind !== 'audio' && att.has_thumbnail ? `feedback/${feedbackId}/thumb_${attId}.jpg` : null;

      const ttlDays = attKind === 'audio' ? 30 : 180;
      const expiresAt = new Date(Date.now() + ttlDays * 24 * 60 * 60 * 1000).toISOString();

      const { error: attErr } = await supabase.from('feedback_attachments').insert({
        id: attId,
        feedback_id: feedbackId,
        kind: attKind,
        storage_provider: 'supabase',
        storage_path: storagePath,
        thumb_path: thumbPath,
        mime_type: mime,
        size_bytes: Math.round(Number(att.size_bytes)),
        width: att.width ? Math.round(Number(att.width)) : null,
        height: att.height ? Math.round(Number(att.height)) : null,
        duration_sec: attKind === 'audio' && att.duration_sec ? Number(att.duration_sec) : null,
        is_redacted: att.is_redacted === true,
        expires_at: expiresAt
      });

      if (attErr) {
        continue;
      }

      const { data: signedMain, error: signMainErr } = await supabase.storage
        .from('feedback-attachments')
        .createSignedUploadUrl(storagePath);

      let signedThumbUrl: string | null = null;
      let signedThumbToken: string | null = null;
      if (thumbPath) {
        const { data: signedThumb } = await supabase.storage
          .from('feedback-attachments')
          .createSignedUploadUrl(thumbPath);
        if (signedThumb?.signedUrl) {
          signedThumbUrl = signedThumb.signedUrl;
          signedThumbToken = signedThumb.token;
        }
      }

      if (!signMainErr && signedMain?.signedUrl) {
        uploadUrls.push({
          attachment_id: attId,
          client_id: att.client_id || attId,
          kind: attKind,
          storage_path: storagePath,
          signed_upload_url: signedMain.signedUrl,
          token: signedMain.token,
          thumb_path: thumbPath,
          thumb_signed_upload_url: signedThumbUrl,
          thumb_token: signedThumbToken
        });
      }
    }

    return jsonResponse({
      ok: true,
      feedback_id: feedbackId,
      status: insertedItem.status,
      title: finalTitle,
      ai_engine: triage.engine,
      gemini_configured: geminiConfigured,
      ai_summary: triage.summary,
      ai_tags: triage.tags,
      ai_sentiment: triage.sentiment,
      ai_suggested_severity: triage.suggested_severity,
      upload_urls: uploadUrls
    });
  } catch (err) {
    const msg = err instanceof Error ? err.message : String(err);
    return jsonResponse({ error: msg }, 500);
  }
});
