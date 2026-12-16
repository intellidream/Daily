// Supabase Edge Function: feedback-admin
// Admin-only control plane for Feedback Hub:
// - Strictly enforces membership in `public.app_admins`
// - Paginated low-egress inbox listing (omits heavy diagnostics_json in list view)
// - Lazy on-demand Signed URLs for screenshots & compressed audio
// - Triage updates, public replies, curated promotion to Public Feature Board
// - On-demand AI Digest & Clustering (Gemini 2.5 Flash with deterministic fallback)
// - Expired Storage media sweep

// @ts-ignore: Resolved via deno.json
import { createClient } from '@supabase/supabase-js';

const corsHeaders = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, x-client-info, apikey, content-type',
  'Access-Control-Allow-Methods': 'POST, OPTIONS'
};

type AdminRequest = {
  action?: string;
  feedback_id?: string;
  proposal_id?: string;
  limit?: number;
  offset?: number;
  status?: string;
  kind?: string;
  module?: string;
  platform?: string;
  severity?: string;
  search?: string;
  include_media?: boolean;
  admin_notes?: string | null;
  public_reply?: string | null;
  duplicate_of?: string | null;
  linked_proposal_id?: string | null;
  title?: string;
  description?: string;
  force_clean_manual?: boolean;
  proposal_op?: 'create' | 'update' | 'delete';
};

function jsonResponse(payload: unknown, status = 200): Response {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { ...corsHeaders, 'Content-Type': 'application/json' }
  });
}

function isRealGeminiKey(raw: string): boolean {
  const trimmed = raw.trim();
  if (trimmed.length < 16) return false;
  const upper = trimmed.toUpperCase();
  return !upper.includes('PLACEHOLDER') && !upper.includes('YOUR_') && !upper.includes('CHANGE_ME');
}

function scrubPublicText(text: string): string {
  return text
    .replace(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}/gi, '')
    .replace(/\b(?:\d{1,3}\.){3}\d{1,3}\b/g, '')
    .replace(/Bearer\s+[A-Za-z0-9\-._~+/]+=*/gi, '')
    .replace(/\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b/g, '')
    .replace(/\s+/g, ' ')
    .trim();
}

type OpenFeedbackForDigest = {
  id: string;
  kind: string;
  module: string;
  platform: string;
  severity: string;
  status: string;
  title: string;
  body: string;
  ai_summary: string | null;
  ai_tags: string[] | null;
};

type DigestTheme = {
  cluster_title: string;
  count: number;
  severity: string;
  module: string;
  feedback_ids: string[];
  recommendation: string;
};

function buildDeterministicDigest(items: OpenFeedbackForDigest[]) {
  const groups = new Map<string, OpenFeedbackForDigest[]>();
  for (const item of items) {
    const key = `${item.module || 'other'}::${item.kind || 'bug'}`;
    const arr = groups.get(key) || [];
    arr.push(item);
    groups.set(key, arr);
  }

  const severityRank: Record<string, number> = { critical: 4, high: 3, medium: 2, low: 1 };
  const themes: DigestTheme[] = [];

  for (const [key, group] of groups.entries()) {
    const [mod, kind] = key.split('::');
    let maxRank = 1;
    let maxSev = 'low';
    for (const g of group) {
      const r = severityRank[g.severity] || 2;
      if (r > maxRank) {
        maxRank = r;
        maxSev = g.severity;
      }
    }
    const sampleTitle = group[0]?.title || `${mod} ${kind}`;
    themes.push({
      cluster_title: group.length === 1 ? sampleTitle : `${mod.toUpperCase()} · ${kind.toUpperCase()} (${group.length})`,
      count: group.length,
      severity: maxSev,
      module: mod,
      feedback_ids: group.map((g) => g.id),
      recommendation:
        kind === 'bug'
          ? `Inspect ${mod} diagnostics & reproduce ${group.length} report(s) on ${Array.from(new Set(group.map((g) => g.platform))).join(', ')}.`
          : `Evaluate ${group.length} user ${kind} item(s) for ${mod} roadmap prioritization.`
    });
  }

  themes.sort((a, b) => (severityRank[b.severity] || 0) - (severityRank[a.severity] || 0) || b.count - a.count);

  const criticalCount = items.filter((i) => i.severity === 'critical').length;
  const highCount = items.filter((i) => i.severity === 'high').length;
  const executiveSummary =
    items.length === 0
      ? 'Inbox clear: zero open feedback items awaiting triage.'
      : `Analyzed ${items.length} open feedback item(s) across ${themes.length} theme cluster(s): ${criticalCount} critical, ${highCount} high-severity.`;

  const topActions = themes.slice(0, 4).map((t) => `[${t.severity.toUpperCase()}] ${t.cluster_title}: ${t.recommendation}`);

  const mdLines = [
    '# DayOne Feedback Hub — Digest Report (Deterministic)',
    `Generated: ${new Date().toISOString()}`,
    '',
    '## Executive Summary',
    executiveSummary,
    '',
    '## Theme Clusters',
    ...themes.map(
      (t) =>
        `- **${t.cluster_title}** (\`${t.module}\`, \`${t.severity}\`, ${t.count} item${t.count === 1 ? '' : 's'}): ${t.recommendation}`
    ),
    '',
    '## Recommended Next Actions',
    ...topActions.map((a, idx) => `${idx + 1}. ${a}`)
  ];

  return {
    ai_engine: 'deterministic',
    gemini_configured: false,
    generated_at: new Date().toISOString(),
    executive_summary: executiveSummary,
    themes: themes.slice(0, 12),
    top_actions: topActions,
    markdown_report: mdLines.join('\n')
  };
}

async function runGeminiDigest(geminiKey: string, items: OpenFeedbackForDigest[]) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 12000);

  try {
    const compactItems = items.slice(0, 40).map((it) => ({
      id: it.id,
      kind: it.kind,
      module: it.module,
      platform: it.platform,
      severity: it.severity,
      title: scrubPublicText(it.title || '').slice(0, 100),
      summary: scrubPublicText(it.ai_summary || it.body || '').slice(0, 220),
      tags: it.ai_tags || []
    }));

    const prompt = `You are a Principal Product & SRE Lead analyzing anonymized feedback for DayOne (multi-platform ecosystem: iOS, macOS, Android, WinUI).
Group these ${compactItems.length} open feedback items into actionable themes/clusters and detect potential duplicates.

Items JSON:
${JSON.stringify(compactItems)}

Return strictly a single JSON object:
{
  "executive_summary": "2-3 sentence overview of top pain points and momentum",
  "themes": [
    {
      "cluster_title": "concise theme name",
      "count": 2,
      "severity": "critical" | "high" | "medium" | "low",
      "module": "primary module name",
      "feedback_ids": ["uuid1", "uuid2"],
      "recommendation": "concrete engineering/product action"
    }
  ],
  "top_actions": ["action 1", "action 2", "action 3"]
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
            temperature: 0.25,
            maxOutputTokens: 2048,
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
    const parsed = JSON.parse(rawText.replace(/^```json\s*/i, '').replace(/```$/i, '').trim());

    const themes: DigestTheme[] = Array.isArray(parsed.themes) ? parsed.themes : [];
    const topActions: string[] = Array.isArray(parsed.top_actions) ? parsed.top_actions.map(String) : [];
    const executiveSummary = String(parsed.executive_summary || 'AI digest generated.');

    const mdLines = [
      `# DayOne Feedback Hub — AI Digest (${model})`,
      `Generated: ${new Date().toISOString()}`,
      '',
      '## Executive Summary',
      executiveSummary,
      '',
      '## Theme Clusters',
      ...themes.map(
        (t) => `- **${t.cluster_title}** (\`${t.module}\`, \`${t.severity}\`, ${t.count} items): ${t.recommendation}`
      ),
      '',
      '## Top Actions',
      ...topActions.map((a, idx) => `${idx + 1}. ${a}`)
    ];

    return {
      ai_engine: 'gemini',
      gemini_configured: true,
      generated_at: new Date().toISOString(),
      executive_summary: executiveSummary,
      themes,
      top_actions: topActions,
      markdown_report: mdLines.join('\n')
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
    const callerId = userData.user.id.toLowerCase();

    // Strict admin gate
    const { data: adminRow, error: adminErr } = await supabase
      .from('app_admins')
      .select('user_id, role')
      .eq('user_id', callerId)
      .maybeSingle();

    if (adminErr || !adminRow) {
      return jsonResponse({ error: 'Forbidden: Feedback Admin access required' }, 403);
    }

    const body: AdminRequest = await req.json().catch(() => ({}));
    const action = (body.action || 'list').trim();

    // @ts-ignore: Deno runtime
    const geminiKey = Deno.env.get('GEMINI_API_KEY') || '';
    const geminiConfigured = isRealGeminiKey(geminiKey);

    if (action === 'list') {
      const limit = Math.min(Math.max(Number(body.limit || 25), 1), 50);
      const offset = Math.max(Number(body.offset || 0), 0);

      let query = supabase
        .from('feedback_items')
        .select(
          'id,created_at,updated_at,user_id,is_anonymous,allow_followup,allow_public_promotion,kind,module,platform,app_version,os_version,device_class,title,body,input_method,status,severity,duplicate_of,linked_proposal_id,public_reply,public_reply_at,ai_summary,ai_tags,ai_sentiment,ai_cluster_key,ai_processed_at',
          { count: 'exact' }
        )
        .order('created_at', { ascending: false })
        .range(offset, offset + limit - 1);

      if (body.status && body.status !== 'all') query = query.eq('status', body.status);
      if (body.kind && body.kind !== 'all') query = query.eq('kind', body.kind);
      if (body.module && body.module !== 'all') query = query.eq('module', body.module);
      if (body.platform && body.platform !== 'all') query = query.eq('platform', body.platform);
      if (body.severity && body.severity !== 'all') query = query.eq('severity', body.severity);
      if (body.search && body.search.trim().length > 0) {
        const s = body.search.trim().replace(/[%_,]/g, ' ');
        query = query.or(`title.ilike.%${s}%,body.ilike.%${s}%,ai_summary.ilike.%${s}%`);
      }

      const { data: items, count, error: listErr } = await query;
      if (listErr) return jsonResponse({ error: listErr.message }, 500);

      const ids = (items || []).map((i: { id: string }) => i.id);
      const attachmentCounts = new Map<string, { total: number; audio: number }>();
      if (ids.length > 0) {
        const { data: atts } = await supabase
          .from('feedback_attachments')
          .select('feedback_id, kind, purged_at')
          .in('feedback_id', ids)
          .is('purged_at', null);

        for (const a of atts || []) {
          const cur = attachmentCounts.get(a.feedback_id) || { total: 0, audio: 0 };
          cur.total += 1;
          if (a.kind === 'audio') cur.audio += 1;
          attachmentCounts.set(a.feedback_id, cur);
        }
      }

      const [{ count: newCount }, { count: criticalCount }] = await Promise.all([
        supabase.from('feedback_items').select('id', { count: 'exact', head: true }).eq('status', 'new'),
        supabase
          .from('feedback_items')
          .select('id', { count: 'exact', head: true })
          .eq('severity', 'critical')
          .in('status', ['new', 'triaged', 'in_progress'])
      ]);

      const enriched = (items || []).map((it: Record<string, unknown>) => {
        const c = attachmentCounts.get(String(it.id)) || { total: 0, audio: 0 };
        return {
          ...it,
          attachment_count: c.total,
          has_audio: c.audio > 0
        };
      });

      return jsonResponse({
        items: enriched,
        total_count: count ?? enriched.length,
        new_count: newCount ?? 0,
        critical_count: criticalCount ?? 0,
        gemini_configured: geminiConfigured
      });
    }

    if (action === 'detail') {
      const feedbackId = (body.feedback_id || '').trim();
      if (!feedbackId) return jsonResponse({ error: 'feedback_id is required' }, 400);

      const { data: item, error: itemErr } = await supabase
        .from('feedback_items')
        .select('*')
        .eq('id', feedbackId)
        .single();
      if (itemErr || !item) return jsonResponse({ error: itemErr?.message || 'Not found' }, 404);

      const { data: attachments } = await supabase
        .from('feedback_attachments')
        .select('*')
        .eq('feedback_id', feedbackId)
        .order('created_at', { ascending: true });

      return jsonResponse({ item, attachments: attachments || [], gemini_configured: geminiConfigured });
    }

    if (action === 'signed_media_urls') {
      const feedbackId = (body.feedback_id || '').trim();
      if (!feedbackId) return jsonResponse({ error: 'feedback_id is required' }, 400);

      const { data: attachments, error: attErr } = await supabase
        .from('feedback_attachments')
        .select('*')
        .eq('feedback_id', feedbackId)
        .is('purged_at', null);

      if (attErr) return jsonResponse({ error: attErr.message }, 500);

      const signed = [];
      for (const att of attachments || []) {
        const { data: mainUrl } = await supabase.storage
          .from('feedback-attachments')
          .createSignedUrl(att.storage_path, 600);
        let thumbUrl: string | null = null;
        if (att.thumb_path) {
          const { data: tUrl } = await supabase.storage
            .from('feedback-attachments')
            .createSignedUrl(att.thumb_path, 600);
          thumbUrl = tUrl?.signedUrl || null;
        }
        signed.push({
          attachment_id: att.id,
          kind: att.kind,
          mime_type: att.mime_type,
          size_bytes: att.size_bytes,
          duration_sec: att.duration_sec,
          signed_url: mainUrl?.signedUrl || null,
          thumb_signed_url: thumbUrl
        });
      }

      return jsonResponse({ feedback_id: feedbackId, media: signed });
    }

    if (action === 'update') {
      const feedbackId = (body.feedback_id || '').trim();
      if (!feedbackId) return jsonResponse({ error: 'feedback_id is required' }, 400);

      const patch: Record<string, unknown> = {};
      if (body.status) patch.status = body.status;
      if (body.severity) patch.severity = body.severity;
      if (body.admin_notes !== undefined) patch.admin_notes = body.admin_notes;
      if (body.duplicate_of !== undefined) patch.duplicate_of = body.duplicate_of;
      if (body.linked_proposal_id !== undefined) patch.linked_proposal_id = body.linked_proposal_id;
      if (body.public_reply !== undefined) {
        patch.public_reply = body.public_reply;
        patch.public_reply_at = body.public_reply && body.public_reply.trim().length > 0 ? new Date().toISOString() : null;
      }

      const { data: updated, error: updErr } = await supabase
        .from('feedback_items')
        .update(patch)
        .eq('id', feedbackId)
        .select('*')
        .single();
      if (updErr) return jsonResponse({ error: updErr.message }, 500);

      // Tighten image attachment retention on closed statuses
      if (body.status && ['resolved', 'wont_fix', 'duplicate'].includes(body.status)) {
        const ninetyDays = new Date(Date.now() + 90 * 24 * 60 * 60 * 1000).toISOString();
        await supabase
          .from('feedback_attachments')
          .update({ expires_at: ninetyDays })
          .eq('feedback_id', feedbackId)
          .in('kind', ['screenshot', 'image'])
          .is('purged_at', null)
          .gt('expires_at', ninetyDays);
      }

      return jsonResponse({ ok: true, item: updated });
    }

    if (action === 'promote_to_proposal') {
      const feedbackId = (body.feedback_id || '').trim();
      if (!feedbackId) return jsonResponse({ error: 'feedback_id is required' }, 400);

      const { data: item, error: itemErr } = await supabase
        .from('feedback_items')
        .select('*')
        .eq('id', feedbackId)
        .single();
      if (itemErr || !item) return jsonResponse({ error: 'Feedback item not found' }, 404);

      if (!item.allow_public_promotion && body.force_clean_manual !== true) {
        return jsonResponse(
          { error: 'User did not opt in to public promotion. Pass force_clean_manual=true only with manually rewritten clean text.' },
          400
        );
      }

      const cleanTitle = scrubPublicText(body.title || item.title || item.ai_summary || 'Community Suggestion').slice(0, 150);
      const cleanDesc = scrubPublicText(body.description || item.ai_summary || item.body).slice(0, 1900);
      const propModule = (body.module || item.module || 'other').toLowerCase();
      const propStatus = body.status || 'planned';

      let proposalRow: Record<string, unknown> | null = null;
      if (body.proposal_id) {
        const { data: existing } = await supabase
          .from('feedback_proposals')
          .select('id, source_feedback_count')
          .eq('id', body.proposal_id)
          .single();
        if (!existing) return jsonResponse({ error: 'Target proposal_id not found' }, 404);
        const { data: updProp, error: updErr } = await supabase
          .from('feedback_proposals')
          .update({ source_feedback_count: Number(existing.source_feedback_count || 1) + 1 })
          .eq('id', body.proposal_id)
          .select('*')
          .single();
        if (updErr) return jsonResponse({ error: updErr.message }, 500);
        proposalRow = updProp;
      } else {
        const { data: insProp, error: insErr } = await supabase
          .from('feedback_proposals')
          .insert({
            title: cleanTitle.length >= 3 ? cleanTitle : 'Community Idea',
            description: cleanDesc.length >= 3 ? cleanDesc : 'Curated community feature request.',
            module: propModule,
            status: propStatus,
            vote_count: 1,
            source_feedback_count: 1,
            created_by: callerId
          })
          .select('*')
          .single();
        if (insErr) return jsonResponse({ error: insErr.message }, 500);
        proposalRow = insProp;
      }

      await supabase
        .from('feedback_items')
        .update({ linked_proposal_id: proposalRow?.id, status: 'planned' })
        .eq('id', feedbackId);

      return jsonResponse({ ok: true, proposal: proposalRow });
    }

    if (action === 'manage_proposal') {
      const op = body.proposal_op || 'update';
      if (op === 'create') {
        const title = scrubPublicText(body.title || '').slice(0, 150);
        const description = scrubPublicText(body.description || '').slice(0, 1900);
        if (title.length < 3 || description.length < 3) {
          return jsonResponse({ error: 'Title and description must be at least 3 characters.' }, 400);
        }
        const { data, error } = await supabase
          .from('feedback_proposals')
          .insert({
            title,
            description,
            module: (body.module || 'other').toLowerCase(),
            status: body.status || 'under_review',
            created_by: callerId
          })
          .select('*')
          .single();
        if (error) return jsonResponse({ error: error.message }, 500);
        return jsonResponse({ ok: true, proposal: data });
      }
      if (op === 'update') {
        if (!body.proposal_id) return jsonResponse({ error: 'proposal_id is required' }, 400);
        const patch: Record<string, unknown> = {};
        if (body.title) patch.title = scrubPublicText(body.title).slice(0, 150);
        if (body.description) patch.description = scrubPublicText(body.description).slice(0, 1900);
        if (body.module) patch.module = body.module.toLowerCase();
        if (body.status) {
          patch.status = body.status;
          patch.shipped_at = body.status === 'shipped' ? new Date().toISOString() : null;
        }
        const { data, error } = await supabase
          .from('feedback_proposals')
          .update(patch)
          .eq('id', body.proposal_id)
          .select('*')
          .single();
        if (error) return jsonResponse({ error: error.message }, 500);
        return jsonResponse({ ok: true, proposal: data });
      }
      if (op === 'delete') {
        if (!body.proposal_id) return jsonResponse({ error: 'proposal_id is required' }, 400);
        const { error } = await supabase.from('feedback_proposals').delete().eq('id', body.proposal_id);
        if (error) return jsonResponse({ error: error.message }, 500);
        return jsonResponse({ ok: true });
      }
    }

    if (action === 'retriage') {
      if (!body.feedback_id) return jsonResponse({ error: 'feedback_id is required' }, 400);
      if (!geminiConfigured) {
        return jsonResponse({
          ok: false,
          ai_engine: 'deterministic',
          error: 'GEMINI_API_KEY is not configured in Supabase Secrets'
        });
      }

      const { data: row, error: rowErr } = await supabase
        .from('feedback_items')
        .select('id, kind, module, platform, title, body')
        .eq('id', body.feedback_id)
        .single();
      if (rowErr || !row) {
        return jsonResponse({ error: rowErr?.message || 'Feedback item not found' }, 404);
      }

      // @ts-ignore: Deno runtime
      const model = Deno.env.get('GEMINI_MODEL')?.trim() || 'gemini-3.5-flash-lite';
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 10000);

      try {
        const prompt = `You are a product triage assistant for the DayOne personal ecosystem app.
Analyze this anonymized user feedback (never invent details; output strict JSON only).

Input:
- Kind: ${row.kind}
- Reported Module: ${row.module}
- Platform: ${row.platform}
- User Title: ${row.title || '(none)'}
- Feedback Text: ${String(row.body || '').slice(0, 3500)}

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

        if (!res.ok) {
          return jsonResponse({
            ok: false,
            ai_engine: 'deterministic',
            error: `Gemini API HTTP ${res.status} (check key/quota)`
          });
        }

        const json = await res.json();
        const parts: Array<{ text?: string; thought?: boolean }> = json?.candidates?.[0]?.content?.parts || [];
        const rawText: string =
          parts.find((p) => typeof p?.text === 'string' && !p?.thought)?.text ||
          parts?.[0]?.text ||
          '';
        if (!rawText) {
          return jsonResponse({
            ok: false,
            ai_engine: 'deterministic',
            error: 'Gemini call returned no structured output (check key/quota)'
          });
        }

        const parsed = JSON.parse(rawText.replace(/^```json\s*/i, '').replace(/```$/i, '').trim());
        const allowedSentiments = new Set(['positive', 'neutral', 'frustrated']);
        const allowedSeverities = new Set(['low', 'medium', 'high', 'critical']);

        const patch = {
          ai_summary: String(parsed.summary || '').trim().slice(0, 400),
          ai_tags: Array.isArray(parsed.tags)
            ? parsed.tags.map((t: unknown) => String(t).toLowerCase().trim()).filter(Boolean).slice(0, 5)
            : [],
          ai_sentiment: allowedSentiments.has(parsed.sentiment) ? parsed.sentiment : 'neutral',
          ai_suggested_module: String(parsed.suggested_module || row.module).toLowerCase().trim().slice(0, 40),
          ai_suggested_severity: allowedSeverities.has(parsed.suggested_severity) ? parsed.suggested_severity : 'medium',
          ai_cluster_key: String(parsed.cluster_key || `${row.module}:${row.kind}`).toLowerCase().trim().slice(0, 64),
          ai_processed_at: new Date().toISOString()
        };

        const { data: updated, error: updErr } = await supabase
          .from('feedback_items')
          .update(patch)
          .eq('id', body.feedback_id)
          .select('*')
          .single();
        if (updErr) return jsonResponse({ error: updErr.message }, 500);

        return jsonResponse({
          ok: true,
          ai_engine: 'gemini',
          model,
          item: updated
        });
      } catch (e) {
        return jsonResponse({
          ok: false,
          ai_engine: 'deterministic',
          error: e instanceof Error ? e.message : 'Gemini retriage failed'
        });
      } finally {
        clearTimeout(timer);
      }
    }

    if (action === 'ai_digest') {
      const { data: openItems, error: openErr } = await supabase
        .from('feedback_items')
        .select('id,kind,module,platform,severity,status,title,body,ai_summary,ai_tags')
        .in('status', ['new', 'triaged', 'planned', 'in_progress'])
        .order('created_at', { ascending: false })
        .limit(40);

      if (openErr) return jsonResponse({ error: openErr.message }, 500);

      const items = (openItems || []) as OpenFeedbackForDigest[];
      if (geminiConfigured && items.length > 0) {
        const aiResult = await runGeminiDigest(geminiKey, items);
        if (aiResult) {
          return jsonResponse(aiResult);
        }
      }

      const fallback = buildDeterministicDigest(items);
      fallback.gemini_configured = geminiConfigured;
      return jsonResponse(fallback);
    }

    if (action === 'sweep_expired_media') {
      const nowIso = new Date().toISOString();
      const { data: expired, error: expErr } = await supabase
        .from('feedback_attachments')
        .select('id, storage_path, thumb_path')
        .is('purged_at', null)
        .lt('expires_at', nowIso)
        .limit(200);

      if (expErr) return jsonResponse({ error: expErr.message }, 500);

      const paths: string[] = [];
      const ids: string[] = [];
      for (const row of expired || []) {
        ids.push(row.id);
        if (row.storage_path) paths.push(row.storage_path);
        if (row.thumb_path) paths.push(row.thumb_path);
      }

      if (paths.length > 0) {
        await supabase.storage.from('feedback-attachments').remove(paths);
      }
      if (ids.length > 0) {
        await supabase.from('feedback_attachments').update({ purged_at: nowIso }).in('id', ids);
      }
      await supabase.rpc('prune_expired_feedback_records');

      return jsonResponse({ ok: true, purged_attachments: ids.length, removed_objects: paths.length });
    }

    return jsonResponse({ error: `Unsupported action: ${action}` }, 400);
  } catch (err) {
    const msg = err instanceof Error ? err.message : String(err);
    return jsonResponse({ error: msg }, 500);
  }
});
