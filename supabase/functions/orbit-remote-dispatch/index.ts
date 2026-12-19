// Supabase Edge Function: orbit-remote-dispatch
// Unified Push Infrastructure for Orbit Constellation Milestone 2:
// - APNs HTTP/2 (.p8 ES256) for iOS, macOS, and watchOS
// - FCM HTTP v1 (OAuth2 RS256) for Android and Wear OS
// Actions: find_ping, battery_guardian, wake_drop

// @ts-ignore: Resolved via deno.json
import { createClient } from '@supabase/supabase-js';

const corsHeaders = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, x-client-info, apikey, content-type',
  'Access-Control-Allow-Methods': 'POST, OPTIONS'
};

type OrbitDeviceRow = {
  id: string;
  user_id: string;
  device_key: string;
  display_name: string;
  platform: string;
  push_provider: string;
  push_token: string | null;
  push_env: string;
  apns_topic: string | null;
  last_state: string;
  last_seen_at: string;
  is_active: boolean;
};

type DispatchRequest = {
  action?: string;
  source_device_key?: string;
  source_device_name?: string;
  target_device_key?: string;
  title?: string;
  body?: string;
  cmd_id?: string;
  extra?: Record<string, string>;
};

const FALLBACK_APNS_TOPICS: Record<string, string> = {
  ios: 'com.intellidream.daily',
  macos: 'com.intellidream.daily.macos',
  watchos: 'com.intellidream.daily.watchkitapp'
};

function base64UrlEncodeBytes(bytes: Uint8Array): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i++) {
    binary += String.fromCharCode(bytes[i]);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '');
}

function base64UrlEncodeJson(obj: unknown): string {
  return base64UrlEncodeBytes(new TextEncoder().encode(JSON.stringify(obj)));
}

function decodePemSecret(rawSecret: string): Uint8Array {
  let text = rawSecret.trim();
  // Support base64-encoded PEM passed as a single-line secret
  if (!text.includes('-----BEGIN')) {
    try {
      const decoded = atob(text.replace(/\s+/g, ''));
      if (decoded.includes('-----BEGIN')) {
        text = decoded;
      }
    } catch {
      // Fall through to normal PEM cleaning
    }
  }
  text = text.replace(/\\n/g, '\n');
  const b64 = text
    .replace(/-----BEGIN [^-]+-----/g, '')
    .replace(/-----END [^-]+-----/g, '')
    .replace(/\s+/g, '');
  const raw = atob(b64);
  const bytes = new Uint8Array(raw.length);
  for (let i = 0; i < raw.length; i++) {
    bytes[i] = raw.charCodeAt(i);
  }
  return bytes;
}

async function createApnsJwt(teamId: string, keyId: string, p8Secret: string): Promise<string> {
  const der = decodePemSecret(p8Secret);
  const key = await crypto.subtle.importKey(
    'pkcs8',
    der.buffer as ArrayBuffer,
    { name: 'ECDSA', namedCurve: 'P-256' },
    false,
    ['sign']
  );
  const header = base64UrlEncodeJson({ alg: 'ES256', kid: keyId });
  const claims = base64UrlEncodeJson({ iss: teamId, iat: Math.floor(Date.now() / 1000) });
  const signingInput = `${header}.${claims}`;
  // WebCrypto ECDSA returns IEEE P1363 raw 64-byte (r || s), which matches JWT ES256 directly.
  const sig = new Uint8Array(
    await crypto.subtle.sign(
      { name: 'ECDSA', hash: 'SHA-256' },
      key,
      new TextEncoder().encode(signingInput)
    )
  );
  return `${signingInput}.${base64UrlEncodeBytes(sig)}`;
}

async function fetchFcmAccessToken(clientEmail: string, privateKeySecret: string): Promise<string> {
  const der = decodePemSecret(privateKeySecret);
  const key = await crypto.subtle.importKey(
    'pkcs8',
    der.buffer as ArrayBuffer,
    { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' },
    false,
    ['sign']
  );
  const nowSec = Math.floor(Date.now() / 1000);
  const header = base64UrlEncodeJson({ alg: 'RS256', typ: 'JWT' });
  const claims = base64UrlEncodeJson({
    iss: clientEmail,
    scope: 'https://www.googleapis.com/auth/firebase.messaging',
    aud: 'https://oauth2.googleapis.com/token',
    iat: nowSec,
    exp: nowSec + 3600
  });
  const signingInput = `${header}.${claims}`;
  const sig = new Uint8Array(
    await crypto.subtle.sign(
      'RSASSA-PKCS1-v1_5',
      key,
      new TextEncoder().encode(signingInput)
    )
  );
  const assertion = `${signingInput}.${base64UrlEncodeBytes(sig)}`;

  const tokenRes = await fetch('https://oauth2.googleapis.com/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({
      grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer',
      assertion
    })
  });
  if (!tokenRes.ok) {
    const errText = await tokenRes.text();
    throw new Error(`FCM OAuth2 failed (${tokenRes.status}): ${errText}`);
  }
  const json = await tokenRes.json();
  if (!json.access_token) {
    throw new Error('FCM OAuth2 response missing access_token');
  }
  return json.access_token as string;
}

async function sendApnsPush(
  device: OrbitDeviceRow,
  jwt: string,
  action: string,
  sourceDeviceKey: string,
  sourceDeviceName: string,
  title: string,
  body: string,
  cmdId: string,
  extra: Record<string, string>
): Promise<{ ok: boolean; status: number; shouldPrune: boolean; error?: string }> {
  const token = device.push_token?.trim();
  if (!token) return { ok: false, status: 0, shouldPrune: false, error: 'missing_token' };

  const topic = device.apns_topic || FALLBACK_APNS_TOPICS[device.platform] || 'com.intellidream.daily';
  const host = device.push_env === 'sandbox' ? 'api.sandbox.push.apple.com' : 'api.push.apple.com';
  const url = `https://${host}/3/device/${token}`;

  const isFind = action === 'find_ping';
  const isPositronApproval = action === 'positron_approval_needed';
  const isPositronDone = action === 'positron_mission_done';
  const isPositronWake = action === 'positron_wake_node';
  const isUrgent =
    isFind ||
    isPositronApproval ||
    isPositronWake ||
    action === 'haptic_nudge' ||
    action === 'screen_director' ||
    action === 'wake_drop' ||
    action === 'camera_share';
  const expiration = Math.floor(Date.now() / 1000) + (isFind ? 30 : action === 'camera_share' ? 60 : isPositronApproval ? 900 : 300);

  const apsPayload: Record<string, unknown> = {
    alert: { title, body },
    'interruption-level': isFind || action === 'camera_share' || isPositronApproval ? 'time-sensitive' : 'active'
  };
  if (isPositronApproval) {
    apsPayload['category'] = 'POSITRON_APPROVAL';
  } else if (isPositronDone) {
    apsPayload['category'] = 'POSITRON_DONE';
  }
  if (isFind || isPositronApproval || isPositronDone || action === 'wake_drop' || action === 'camera_share' || (action === 'haptic_nudge' && device.platform === 'watchos')) {
    apsPayload['sound'] = 'default';
  }
  if (isFind) {
    apsPayload['mutable-content'] = 1;
  }

  const apnsBody = JSON.stringify({
    aps: apsPayload,
    orbit_action: action,
    source_device_key: sourceDeviceKey,
    source_device_name: sourceDeviceName,
    cmd_id: cmdId,
    ...extra
  });

  const res = await fetch(url, {
    method: 'POST',
    headers: {
      authorization: `bearer ${jwt}`,
      'apns-topic': topic,
      'apns-push-type': 'alert',
      'apns-priority': isUrgent ? '10' : '5',
      'apns-expiration': String(expiration),
      'content-type': 'application/json'
    },
    body: apnsBody
  });

  if (res.ok) {
    return { ok: true, status: res.status, shouldPrune: false };
  }

  const errText = await res.text().catch(() => '');
  const shouldPrune = res.status === 410 || (res.status === 400 && errText.includes('BadDeviceToken'));
  return { ok: false, status: res.status, shouldPrune, error: errText || `HTTP ${res.status}` };
}

async function sendFcmPush(
  device: OrbitDeviceRow,
  projectId: string,
  accessToken: string,
  action: string,
  sourceDeviceKey: string,
  sourceDeviceName: string,
  title: string,
  body: string,
  cmdId: string,
  extra: Record<string, string>
): Promise<{ ok: boolean; status: number; shouldPrune: boolean; error?: string }> {
  const token = device.push_token?.trim();
  if (!token) return { ok: false, status: 0, shouldPrune: false, error: 'missing_token' };

  const isUrgent =
    action === 'find_ping' ||
    action === 'positron_approval_needed' ||
    action === 'positron_wake_node' ||
    action === 'haptic_nudge' ||
    action === 'screen_director' ||
    action === 'wake_drop' ||
    action === 'camera_share';
  const dataPayload: Record<string, string> = {
    orbit_action: action,
    source_device_key: sourceDeviceKey,
    source_device_name: sourceDeviceName,
    cmd_id: cmdId,
    title,
    body
  };
  for (const [k, v] of Object.entries(extra)) {
    if (typeof v === 'string') dataPayload[k] = v;
  }

  // Send data-only message so OrbitFirebaseMessagingService.onMessageReceived runs even when killed.
  const fcmPayload = {
    message: {
      token,
      data: dataPayload,
      android: {
        priority: isUrgent ? 'HIGH' : 'NORMAL',
        ttl: action === 'find_ping' ? '30s' : action === 'camera_share' ? '60s' : '300s'
      }
    }
  };

  const url = `https://fcm.googleapis.com/v1/projects/${projectId}/messages:send`;
  const res = await fetch(url, {
    method: 'POST',
    headers: {
      authorization: `Bearer ${accessToken}`,
      'content-type': 'application/json'
    },
    body: JSON.stringify(fcmPayload)
  });

  if (res.ok) {
    return { ok: true, status: res.status, shouldPrune: false };
  }

  const errText = await res.text().catch(() => '');
  const shouldPrune =
    res.status === 404 ||
    errText.includes('UNREGISTERED') ||
    errText.includes('registration-token-not-registered');
  return { ok: false, status: res.status, shouldPrune, error: errText || `HTTP ${res.status}` };
}

// @ts-ignore: Deno runtime
Deno.serve(async (req: Request) => {
  if (req.method === 'OPTIONS') {
    return new Response('ok', { headers: corsHeaders });
  }

  try {
    // @ts-ignore: Deno runtime
    const supabaseUrl = Deno.env.get('SUPABASE_URL') || '';
    // @ts-ignore: Deno runtime
    const supabaseServiceKey = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY') || '';
    if (!supabaseUrl || !supabaseServiceKey) {
      return new Response(JSON.stringify({ error: 'Missing Supabase server credentials' }), {
        status: 500,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    const authHeader = req.headers.get('Authorization') || '';
    const jwtToken = authHeader.replace(/^Bearer\s+/i, '').trim();
    if (!jwtToken) {
      return new Response(JSON.stringify({ error: 'Unauthorized: missing bearer token' }), {
        status: 401,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    const supabase = createClient(supabaseUrl, supabaseServiceKey);
    const { data: userData, error: authErr } = await supabase.auth.getUser(jwtToken);
    if (authErr || !userData?.user?.id) {
      return new Response(JSON.stringify({ error: 'Unauthorized: invalid session token' }), {
        status: 401,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }
    const userId = userData.user.id.toLowerCase();

    const body: DispatchRequest = await req.json().catch(() => ({}));
    const action = (body.action || '').trim();
    if (
      ![
        'find_ping',
        'battery_guardian',
        'wake_drop',
        'haptic_nudge',
        'screen_director',
        'camera_share',
        'positron_approval_needed',
        'positron_mission_done',
        'positron_wake_node'
      ].includes(action)
    ) {
      return new Response(JSON.stringify({ error: `Unsupported action: ${action}` }), {
        status: 400,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    const sourceDeviceKey = (body.source_device_key || '').trim();
    const sourceDeviceName = (body.source_device_name || 'Orbit Device').trim();
    const targetDeviceKey = (body.target_device_key || 'all').trim();
    const cmdId = (body.cmd_id || crypto.randomUUID()).trim();
    const title = (body.title || (action === 'find_ping' ? 'Find My Device' : 'Orbit Constellation')).trim();
    const msgBody = (
      body.body ||
      (action === 'find_ping' ? `${sourceDeviceName} is ringing this device` : 'New activity in Orbit')
    ).trim();
    const extra = body.extra || {};

    const { data: rows, error: dbErr } = await supabase
      .from('orbit_devices')
      .select('id,user_id,device_key,display_name,platform,push_provider,push_token,push_env,apns_topic,last_state,last_seen_at,is_active')
      .eq('user_id', userId)
      .eq('is_active', true);

    if (dbErr) {
      return new Response(JSON.stringify({ error: dbErr.message }), {
        status: 500,
        headers: { ...corsHeaders, 'Content-Type': 'application/json' }
      });
    }

    const allRemoteWithPush = ((rows || []) as OrbitDeviceRow[]).filter(
      (d) =>
        d.device_key !== sourceDeviceKey &&
        !!d.push_token &&
        d.push_provider !== 'none' &&
        !(extra.exclude_watches === 'true' && (d.platform === 'watchos' || d.platform === 'wearos'))
    );

    // Lazy best-effort cleanup for expired file drop blobs when a file drop dispatch runs
    if (action === 'wake_drop' && extra.drop_type === 'file') {
      try {
        const nowIso = new Date().toISOString();
        const { data: expired } = await supabase
          .from('orbit_drops')
          .select('id,storage_path')
          .eq('user_id', userId)
          .lt('expires_at', nowIso)
          .not('storage_path', 'is', null)
          .limit(10);
        if (expired && expired.length > 0) {
          const paths = expired
            .map((r: { storage_path: string | null }) => r.storage_path)
            .filter((p): p is string => typeof p === 'string' && p.length > 0);
          if (paths.length > 0) {
            await supabase.storage.from('orbit-drops').remove(paths);
          }
          const ids = expired.map((r: { id: string }) => r.id);
          await supabase.from('orbit_drops').delete().in('id', ids).eq('user_id', userId);
        }
      } catch {
        // Non-fatal lazy cleanup
      }
    }

    let targets: OrbitDeviceRow[] = [];
    if (action === 'battery_guardian') {
      // Strictly route to the single most recently active remote device
      const sorted = [...allRemoteWithPush].sort((a, b) => {
        const aActive = a.last_state === 'active' ? 1 : 0;
        const bActive = b.last_state === 'active' ? 1 : 0;
        if (aActive !== bActive) return bActive - aActive;
        return new Date(b.last_seen_at).getTime() - new Date(a.last_seen_at).getTime();
      });
      if (sorted.length > 0) targets = [sorted[0]];
    } else if (targetDeviceKey === 'all' || targetDeviceKey === '') {
      targets = allRemoteWithPush;
    } else {
      targets = allRemoteWithPush.filter((d) => d.device_key === targetDeviceKey);
    }

    if (targets.length === 0) {
      return new Response(
        JSON.stringify({ ok: true, sent: 0, failed: 0, pruned: 0, reason: 'no_push_targets' }),
        { status: 200, headers: { ...corsHeaders, 'Content-Type': 'application/json' } }
      );
    }

    // Load optional APNs & FCM secrets lazily based on selected targets
    const needsApns = targets.some((t) => t.push_provider === 'apns');
    const needsFcm = targets.some((t) => t.push_provider === 'fcm');

    let apnsJwt: string | null = null;
    if (needsApns) {
      // @ts-ignore: Deno runtime
      const teamId = Deno.env.get('APNS_TEAM_ID') || '';
      // @ts-ignore: Deno runtime
      const keyId = Deno.env.get('APNS_KEY_ID') || '';
      // @ts-ignore: Deno runtime
      const p8 = Deno.env.get('APNS_PRIVATE_KEY_P8') || '';
      if (teamId && keyId && p8) {
        apnsJwt = await createApnsJwt(teamId, keyId, p8);
      }
    }

    let fcmToken: string | null = null;
    // @ts-ignore: Deno runtime
    const fcmProjectId = Deno.env.get('FCM_PROJECT_ID') || '';
    if (needsFcm) {
      // @ts-ignore: Deno runtime
      const fcmEmail = Deno.env.get('FCM_CLIENT_EMAIL') || '';
      // @ts-ignore: Deno runtime
      const fcmKey = Deno.env.get('FCM_PRIVATE_KEY') || '';
      if (fcmProjectId && fcmEmail && fcmKey) {
        fcmToken = await fetchFcmAccessToken(fcmEmail, fcmKey);
      }
    }

    let sent = 0;
    let failed = 0;
    let pruned = 0;
    const outcomes: Array<Record<string, unknown>> = [];

    for (const dev of targets) {
      if (dev.push_provider === 'apns') {
        if (!apnsJwt) {
          failed++;
          outcomes.push({ device_key: dev.device_key, ok: false, error: 'apns_secrets_not_configured' });
          continue;
        }
        let usedEnv = dev.push_env;
        let r = await sendApnsPush(dev, apnsJwt, action, sourceDeviceKey, sourceDeviceName, title, msgBody, cmdId, extra);
        if (!r.ok && r.status === 400 && (r.error || '').includes('BadDeviceToken')) {
          const altEnv = dev.push_env === 'sandbox' ? 'production' : 'sandbox';
          const retryRes = await sendApnsPush(
            { ...dev, push_env: altEnv },
            apnsJwt,
            action,
            sourceDeviceKey,
            sourceDeviceName,
            title,
            msgBody,
            cmdId,
            extra
          );
          if (retryRes.ok) {
            r = retryRes;
            usedEnv = altEnv;
            await supabase
              .from('orbit_devices')
              .update({ push_env: altEnv })
              .eq('id', dev.id)
              .eq('user_id', userId);
          }
        }
        if (r.ok) sent++;
        else failed++;
        if (!r.ok && r.shouldPrune) {
          pruned++;
          await supabase.from('orbit_devices').update({ push_token: null }).eq('id', dev.id).eq('user_id', userId);
        }
        outcomes.push({ device_key: dev.device_key, provider: 'apns', env: usedEnv, ...r });
      } else if (dev.push_provider === 'fcm') {
        if (!fcmToken || !fcmProjectId) {
          failed++;
          outcomes.push({ device_key: dev.device_key, ok: false, error: 'fcm_secrets_not_configured' });
          continue;
        }
        const r = await sendFcmPush(dev, fcmProjectId, fcmToken, action, sourceDeviceKey, sourceDeviceName, title, msgBody, cmdId, extra);
        if (r.ok) sent++;
        else failed++;
        if (r.shouldPrune) {
          pruned++;
          await supabase.from('orbit_devices').update({ push_token: null }).eq('id', dev.id).eq('user_id', userId);
        }
        outcomes.push({ device_key: dev.device_key, provider: 'fcm', ...r });
      }
    }

    return new Response(
      JSON.stringify({ ok: true, sent, failed, pruned, targets: outcomes }),
      { status: 200, headers: { ...corsHeaders, 'Content-Type': 'application/json' } }
    );
  } catch (err: unknown) {
    const message = err instanceof Error ? err.message : String(err);
    console.error('[orbit-remote-dispatch] error:', message);
    return new Response(JSON.stringify({ error: message }), {
      status: 500,
      headers: { ...corsHeaders, 'Content-Type': 'application/json' }
    });
  }
});
