-- Migration: 20261219000001_positron_control_plane.sql
-- Description:
--   Orbit · Positron Phase 1 Lean Control Plane:
--   1. `public.positron_nodes` — Registered Positron engineering runner daemons
--      (macOS, Windows 11, Linux) with allowlisted project slugs, detected providers,
--      and throttled quota snapshots (<= 4 KB each).
--   2. `public.positron_missions` — Durable remote command & approval queue for 5G /
--      smartwatch dispatch, Human-in-the-Loop approvals, and <= 4 KB redacted summaries.
--      Zero raw token streaming, zero build stdout, zero binary logs.
--   3. Strict initplan-safe RLS, defensive UTF-8 truncation trigger, Realtime membership,
--      and hourly `pg_cron` expiration cleanup (preserving pinned missions).

BEGIN;

-- ============================================================================
-- 1. Table: `public.positron_nodes`
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.positron_nodes (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    device_key text NOT NULL,
    display_name text NOT NULL,
    platform text NOT NULL
        CHECK (platform IN ('macos', 'windows', 'linux')),
    daemon_version text NOT NULL,
    status text NOT NULL DEFAULT 'offline'
        CHECK (status IN ('online', 'busy', 'offline')),
    lan_host text,
    lan_port integer
        CHECK (lan_port IS NULL OR (lan_port > 0 AND lan_port < 65536)),
    capabilities_json jsonb NOT NULL DEFAULT '{}'::jsonb,
    projects_json jsonb NOT NULL DEFAULT '[]'::jsonb
        CHECK (octet_length(projects_json::text) <= 4096),
    providers_json jsonb NOT NULL DEFAULT '[]'::jsonb
        CHECK (octet_length(providers_json::text) <= 4096),
    quota_snapshot_json jsonb NOT NULL DEFAULT '{}'::jsonb
        CHECK (octet_length(quota_snapshot_json::text) <= 4096),
    quota_updated_at timestamptz,
    last_seen_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    CONSTRAINT uq_positron_nodes_user_device_key UNIQUE (user_id, device_key)
);

CREATE INDEX IF NOT EXISTS idx_positron_nodes_user_seen
    ON public.positron_nodes (user_id, last_seen_at DESC);

DROP TRIGGER IF EXISTS trg_touch_positron_nodes_updated_at ON public.positron_nodes;
CREATE TRIGGER trg_touch_positron_nodes_updated_at
    BEFORE INSERT OR UPDATE ON public.positron_nodes
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.positron_nodes ENABLE ROW LEVEL SECURITY;

REVOKE ALL ON public.positron_nodes FROM anon;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.positron_nodes TO authenticated;

DROP POLICY IF EXISTS "Users can select own positron_nodes" ON public.positron_nodes;
CREATE POLICY "Users can select own positron_nodes"
    ON public.positron_nodes FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can insert own positron_nodes" ON public.positron_nodes;
CREATE POLICY "Users can insert own positron_nodes"
    ON public.positron_nodes FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can update own positron_nodes" ON public.positron_nodes;
CREATE POLICY "Users can update own positron_nodes"
    ON public.positron_nodes FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can delete own positron_nodes" ON public.positron_nodes;
CREATE POLICY "Users can delete own positron_nodes"
    ON public.positron_nodes FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

-- ============================================================================
-- 2. Table: `public.positron_missions`
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.positron_missions (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    target_node_key text NOT NULL,
    source_device_key text NOT NULL,
    source_device_name text NOT NULL,
    project_slug text NOT NULL,
    provider text NOT NULL DEFAULT 'antigravity',
    model text,
    effort text,
    execution_mode text NOT NULL DEFAULT 'safe-worktree'
        CHECK (execution_mode IN ('plan', 'safe-worktree', 'auto-sandbox')),
    worktree_branch text,
    title text,
    prompt_text text NOT NULL
        CHECK (char_length(prompt_text) <= 8000),
    status text NOT NULL DEFAULT 'queued'
        CHECK (status IN ('queued', 'running', 'awaiting_approval', 'completed', 'failed', 'cancelled')),
    pending_approval_json jsonb
        CHECK (pending_approval_json IS NULL OR octet_length(pending_approval_json::text) <= 1024),
    approval_decision_json jsonb
        CHECK (approval_decision_json IS NULL OR octet_length(approval_decision_json::text) <= 512),
    summary_markdown text
        CHECK (summary_markdown IS NULL OR octet_length(summary_markdown) <= 4096),
    files_changed_json jsonb
        CHECK (files_changed_json IS NULL OR octet_length(files_changed_json::text) <= 2048),
    pr_url text,
    usage_json jsonb
        CHECK (usage_json IS NULL OR octet_length(usage_json::text) <= 1024),
    is_pinned boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    expires_at timestamptz NOT NULL DEFAULT (timezone('utc'::text, now()) + interval '14 days')
);

CREATE INDEX IF NOT EXISTS idx_positron_missions_user_updated
    ON public.positron_missions (user_id, updated_at DESC);

CREATE INDEX IF NOT EXISTS idx_positron_missions_queue
    ON public.positron_missions (user_id, target_node_key, status)
    WHERE status IN ('queued', 'awaiting_approval');

CREATE OR REPLACE FUNCTION public.trg_fn_positron_guard_mission()
RETURNS trigger
LANGUAGE plpgsql
SET search_path TO 'public'
AS $$
BEGIN
    IF NEW.summary_markdown IS NOT NULL AND octet_length(NEW.summary_markdown) > 4096 THEN
        NEW.summary_markdown := left(NEW.summary_markdown, 1800) || E'\n\n… [truncated — open on LAN/local for full report]';
    END IF;
    NEW.updated_at := timezone('utc'::text, now());
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_guard_positron_missions ON public.positron_missions;
CREATE TRIGGER trg_guard_positron_missions
    BEFORE INSERT OR UPDATE ON public.positron_missions
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_positron_guard_mission();

ALTER TABLE public.positron_missions ENABLE ROW LEVEL SECURITY;

REVOKE ALL ON public.positron_missions FROM anon;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.positron_missions TO authenticated;

DROP POLICY IF EXISTS "Users can select own positron_missions" ON public.positron_missions;
CREATE POLICY "Users can select own positron_missions"
    ON public.positron_missions FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can insert own positron_missions" ON public.positron_missions;
CREATE POLICY "Users can insert own positron_missions"
    ON public.positron_missions FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can update own positron_missions" ON public.positron_missions;
CREATE POLICY "Users can update own positron_missions"
    ON public.positron_missions FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can delete own positron_missions" ON public.positron_missions;
CREATE POLICY "Users can delete own positron_missions"
    ON public.positron_missions FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

-- ============================================================================
-- 3. Realtime Publication Membership (Metadata Only — Zero Token Streaming)
-- ============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_publication_tables
        WHERE pubname = 'supabase_realtime' AND schemaname = 'public' AND tablename = 'positron_nodes'
    ) THEN
        ALTER PUBLICATION supabase_realtime ADD TABLE public.positron_nodes;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_publication_tables
        WHERE pubname = 'supabase_realtime' AND schemaname = 'public' AND tablename = 'positron_missions'
    ) THEN
        ALTER PUBLICATION supabase_realtime ADD TABLE public.positron_missions;
    END IF;
END $$;

-- ============================================================================
-- 4. Hourly `pg_cron` Pruning for Expired Unpinned Missions
-- ============================================================================

CREATE OR REPLACE FUNCTION public.prune_expired_positron_missions()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path TO 'public'
AS $$
BEGIN
    DELETE FROM public.positron_missions
    WHERE is_pinned = false
      AND expires_at < timezone('utc'::text, now());
END;
$$;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'cron') THEN
        IF NOT EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'positron_missions_prune_expired') THEN
            PERFORM cron.schedule(
                'positron_missions_prune_expired',
                '17 * * * *',
                'SELECT public.prune_expired_positron_missions();'
            );
        END IF;
    END IF;
EXCEPTION
    WHEN undefined_table OR insufficient_privilege THEN
        NULL;
END $$;

COMMIT;
