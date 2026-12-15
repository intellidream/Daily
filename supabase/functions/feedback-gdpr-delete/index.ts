// Supabase Edge Function: feedback-gdpr-delete
// GDPR Article 17 hard-delete:
// - Verifies caller owns the feedback item (`user_id == auth.uid()`) OR is an app admin
// - Purges all associated objects (screenshots, thumbnails, compressed audio) from Storage
// - Deletes the feedback_items row (cascading feedback_attachments)

// @ts-ignore: Resolved via deno.json
import { createClient } from '@supabase/supabase-js';

const corsHeaders = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, x-client-info, apikey, content-type',
  'Access-Control-Allow-Methods': 'POST, DELETE, OPTIONS'
};

function jsonResponse(payload: unknown, status = 200): Response {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { ...corsHeaders, 'Content-Type': 'application/json' }
  });
}

// @ts-ignore: Deno runtime
Deno.serve(async (req: Request) => {
  if (req.method === 'OPTIONS') {
    return new Response('ok', { headers: corsHeaders });
  }
  if (req.method !== 'POST' && req.method !== 'DELETE') {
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

    const body = await req.json().catch(() => ({})) as { feedback_id?: string };
    const feedbackId = (body.feedback_id || '').trim();
    if (!feedbackId) {
      return jsonResponse({ error: 'feedback_id is required' }, 400);
    }

    const { data: item, error: itemErr } = await supabase
      .from('feedback_items')
      .select('id, user_id')
      .eq('id', feedbackId)
      .maybeSingle();

    if (itemErr || !item) {
      return jsonResponse({ error: 'Feedback item not found' }, 404);
    }

    let isAllowed = (item.user_id || '').toLowerCase() === callerId;
    if (!isAllowed) {
      const { data: adminRow } = await supabase
        .from('app_admins')
        .select('user_id')
        .eq('user_id', callerId)
        .maybeSingle();
      isAllowed = !!adminRow;
    }

    if (!isAllowed) {
      return jsonResponse({ error: 'Forbidden: you can only delete your own feedback items' }, 403);
    }

    const { data: attachments } = await supabase
      .from('feedback_attachments')
      .select('storage_path, thumb_path')
      .eq('feedback_id', feedbackId);

    const objectPaths: string[] = [];
    for (const att of attachments || []) {
      if (att.storage_path) objectPaths.push(att.storage_path);
      if (att.thumb_path) objectPaths.push(att.thumb_path);
    }

    if (objectPaths.length > 0) {
      await supabase.storage.from('feedback-attachments').remove(objectPaths);
    }

    const { error: delErr } = await supabase
      .from('feedback_items')
      .delete()
      .eq('id', feedbackId);

    if (delErr) {
      return jsonResponse({ error: delErr.message }, 500);
    }

    return jsonResponse({
      ok: true,
      deleted_id: feedbackId,
      purged_files_count: objectPaths.length
    });
  } catch (err) {
    const msg = err instanceof Error ? err.message : String(err);
    return jsonResponse({ error: msg }, 500);
  }
});
