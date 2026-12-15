-- Migration: 20261215000001_feedback_hub.sql
-- Description:
--   Ecosystem Feedback Hub (Privacy-First, Zero-Realtime, Low-Egress):
--   1. `private` schema helpers: `private.is_app_admin()`, `private.feedback_rate_limits`, `public.app_admins`, `public.check_is_feedback_admin()`
--   2. `public.feedback_proposals` & `public.feedback_proposal_votes` + atomic RPC `public.toggle_proposal_vote(uuid)`
--   3. `public.feedback_items` (Private Inbox, column-level `admin_notes` isolation)
--   4. `public.feedback_attachments` (metadata + 30d audio / 90d-180d screenshot TTL)
--   5. Private Storage bucket `feedback-attachments` (512 KB per-object cap, strict MIME allowlist)
--   6. Daily `pg_cron` retention hygiene `public.prune_expired_feedback_records()`
--   NOTE: Intentionally EXCLUDED from `supabase_realtime` publication (zero WALRUS/egress overhead).

BEGIN;

-- ============================================================================
-- 1. Private Schema, Admin Registry & Rate Limit Table
-- ============================================================================

CREATE SCHEMA IF NOT EXISTS private;
REVOKE ALL ON SCHEMA private FROM PUBLIC, anon, authenticated;

CREATE TABLE IF NOT EXISTS public.app_admins (
    user_id uuid PRIMARY KEY REFERENCES auth.users(id) ON DELETE CASCADE,
    role text NOT NULL DEFAULT 'admin' CHECK (role IN ('admin', 'super_admin')),
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())
);

ALTER TABLE public.app_admins ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.app_admins FROM PUBLIC, anon, authenticated;

-- Bootstrap primary super_admin safely if present in auth.users
INSERT INTO public.app_admins (user_id, role)
SELECT id, 'super_admin'
FROM auth.users
WHERE id = '32b8b75f-a0b0-4686-8519-f790f0b3822a'
ON CONFLICT (user_id) DO NOTHING;

CREATE OR REPLACE FUNCTION private.is_app_admin()
RETURNS boolean
LANGUAGE sql
SECURITY DEFINER
SET search_path = ''
AS $$
    SELECT EXISTS (
        SELECT 1
        FROM public.app_admins
        WHERE user_id = (SELECT auth.uid())
    );
$$;

REVOKE ALL ON FUNCTION private.is_app_admin() FROM PUBLIC, anon, authenticated;

CREATE OR REPLACE FUNCTION public.check_is_feedback_admin()
RETURNS boolean
LANGUAGE sql
SECURITY DEFINER
SET search_path = ''
AS $$
    SELECT EXISTS (
        SELECT 1
        FROM public.app_admins
        WHERE user_id = (SELECT auth.uid())
    );
$$;

REVOKE ALL ON FUNCTION public.check_is_feedback_admin() FROM PUBLIC, anon;
GRANT EXECUTE ON FUNCTION public.check_is_feedback_admin() TO authenticated;

CREATE TABLE IF NOT EXISTS private.feedback_rate_limits (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_hash text NOT NULL,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())
);

CREATE INDEX IF NOT EXISTS idx_feedback_rate_limits_hash_created
    ON private.feedback_rate_limits (user_hash, created_at DESC);

CREATE OR REPLACE FUNCTION public.check_and_record_feedback_rate_limit(
    p_user_hash text,
    p_max_per_hour int DEFAULT 10
)
RETURNS boolean
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = ''
AS $$
DECLARE
    v_recent_count int;
BEGIN
    SELECT count(*)::int INTO v_recent_count
    FROM private.feedback_rate_limits
    WHERE user_hash = p_user_hash
      AND created_at >= timezone('utc'::text, now()) - INTERVAL '1 hour';

    IF v_recent_count >= p_max_per_hour THEN
        RETURN false;
    END IF;

    INSERT INTO private.feedback_rate_limits (user_hash)
    VALUES (p_user_hash);

    RETURN true;
END;
$$;

REVOKE ALL ON FUNCTION public.check_and_record_feedback_rate_limit(text, int) FROM PUBLIC, anon, authenticated;
GRANT EXECUTE ON FUNCTION public.check_and_record_feedback_rate_limit(text, int) TO service_role;

-- ============================================================================
-- 2. Ensure Monotonic UTC `updated_at` Trigger Function Exists
-- ============================================================================

CREATE OR REPLACE FUNCTION public.trg_fn_touch_updated_at_utc()
RETURNS trigger
LANGUAGE plpgsql
SET search_path TO 'public'
AS $$
BEGIN
    NEW.updated_at := timezone('utc'::text, now());
    RETURN NEW;
END;
$$;

-- ============================================================================
-- 3. Public Curated Feature Board (`feedback_proposals` & `feedback_proposal_votes`)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.feedback_proposals (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    title text NOT NULL CHECK (char_length(title) BETWEEN 3 AND 160),
    description text NOT NULL CHECK (char_length(description) BETWEEN 3 AND 2000),
    module text NOT NULL DEFAULT 'other',
    status text NOT NULL DEFAULT 'under_review'
        CHECK (status IN ('under_review', 'planned', 'in_progress', 'shipped', 'declined')),
    vote_count int NOT NULL DEFAULT 0 CHECK (vote_count >= 0),
    source_feedback_count int NOT NULL DEFAULT 1 CHECK (source_feedback_count >= 0),
    created_by uuid NULL REFERENCES auth.users(id) ON DELETE SET NULL,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    shipped_at timestamptz NULL
);

CREATE INDEX IF NOT EXISTS idx_feedback_proposals_status_votes
    ON public.feedback_proposals (status, vote_count DESC, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_feedback_proposals_created_by
    ON public.feedback_proposals (created_by)
    WHERE created_by IS NOT NULL;

DROP TRIGGER IF EXISTS trg_touch_feedback_proposals_updated_at ON public.feedback_proposals;
CREATE TRIGGER trg_touch_feedback_proposals_updated_at
    BEFORE INSERT OR UPDATE ON public.feedback_proposals
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.feedback_proposals ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.feedback_proposals FROM PUBLIC, anon;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.feedback_proposals TO authenticated;

DROP POLICY IF EXISTS "Authenticated users can read feedback_proposals" ON public.feedback_proposals;
CREATE POLICY "Authenticated users can read feedback_proposals"
    ON public.feedback_proposals FOR SELECT
    TO authenticated
    USING (true);

DROP POLICY IF EXISTS "Admins can insert feedback_proposals" ON public.feedback_proposals;
CREATE POLICY "Admins can insert feedback_proposals"
    ON public.feedback_proposals FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT private.is_app_admin()));

DROP POLICY IF EXISTS "Admins can update feedback_proposals" ON public.feedback_proposals;
CREATE POLICY "Admins can update feedback_proposals"
    ON public.feedback_proposals FOR UPDATE
    TO authenticated
    USING ((SELECT private.is_app_admin()))
    WITH CHECK ((SELECT private.is_app_admin()));

DROP POLICY IF EXISTS "Admins can delete feedback_proposals" ON public.feedback_proposals;
CREATE POLICY "Admins can delete feedback_proposals"
    ON public.feedback_proposals FOR DELETE
    TO authenticated
    USING ((SELECT private.is_app_admin()));

CREATE TABLE IF NOT EXISTS public.feedback_proposal_votes (
    proposal_id uuid NOT NULL REFERENCES public.feedback_proposals(id) ON DELETE CASCADE,
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    PRIMARY KEY (proposal_id, user_id)
);

CREATE INDEX IF NOT EXISTS idx_feedback_proposal_votes_user_id
    ON public.feedback_proposal_votes (user_id);

ALTER TABLE public.feedback_proposal_votes ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.feedback_proposal_votes FROM PUBLIC, anon;
GRANT SELECT ON public.feedback_proposal_votes TO authenticated;

DROP POLICY IF EXISTS "Users can select own proposal votes" ON public.feedback_proposal_votes;
CREATE POLICY "Users can select own proposal votes"
    ON public.feedback_proposal_votes FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

CREATE OR REPLACE FUNCTION public.toggle_proposal_vote(p_proposal_id uuid)
RETURNS jsonb
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = ''
AS $$
DECLARE
    v_uid uuid := (SELECT auth.uid());
    v_voted boolean := false;
    v_count int := 0;
BEGIN
    IF v_uid IS NULL THEN
        RAISE EXCEPTION 'Authentication required to vote';
    END IF;

    IF NOT EXISTS (SELECT 1 FROM public.feedback_proposals WHERE id = p_proposal_id) THEN
        RAISE EXCEPTION 'Proposal not found';
    END IF;

    DELETE FROM public.feedback_proposal_votes
    WHERE proposal_id = p_proposal_id AND user_id = v_uid;

    IF FOUND THEN
        v_voted := false;
    ELSE
        INSERT INTO public.feedback_proposal_votes (proposal_id, user_id)
        VALUES (p_proposal_id, v_uid)
        ON CONFLICT (proposal_id, user_id) DO NOTHING;
        v_voted := true;
    END IF;

    UPDATE public.feedback_proposals p
    SET vote_count = (
        SELECT count(*)::int
        FROM public.feedback_proposal_votes v
        WHERE v.proposal_id = p_proposal_id
    )
    WHERE p.id = p_proposal_id
    RETURNING p.vote_count INTO v_count;

    RETURN jsonb_build_object(
        'proposal_id', p_proposal_id,
        'voted', v_voted,
        'vote_count', COALESCE(v_count, 0)
    );
END;
$$;

REVOKE ALL ON FUNCTION public.toggle_proposal_vote(uuid) FROM PUBLIC, anon;
GRANT EXECUTE ON FUNCTION public.toggle_proposal_vote(uuid) TO authenticated;

-- ============================================================================
-- 4. Private Feedback Inbox (`public.feedback_items`)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.feedback_items (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    user_id uuid NULL REFERENCES auth.users(id) ON DELETE SET NULL,
    is_anonymous boolean NOT NULL DEFAULT false,
    allow_followup boolean NOT NULL DEFAULT true,
    allow_public_promotion boolean NOT NULL DEFAULT false,
    ai_consent boolean NOT NULL DEFAULT true,
    kind text NOT NULL DEFAULT 'bug'
        CHECK (kind IN ('bug', 'idea', 'ux', 'performance', 'question', 'other')),
    module text NOT NULL DEFAULT 'other',
    platform text NOT NULL
        CHECK (platform IN ('ios', 'macos', 'android', 'winui', 'watchos', 'wearos', 'web', 'other')),
    app_version text NOT NULL DEFAULT '',
    os_version text NOT NULL DEFAULT '',
    device_class text NOT NULL DEFAULT 'unknown',
    title text NOT NULL DEFAULT '' CHECK (char_length(title) <= 200),
    body text NOT NULL CHECK (char_length(body) BETWEEN 1 AND 8000),
    input_method text NOT NULL DEFAULT 'text'
        CHECK (input_method IN ('text', 'voice_stt', 'voice_hybrid')),
    diagnostics_json jsonb NULL
        CHECK (diagnostics_json IS NULL OR octet_length(diagnostics_json::text) <= 16384),
    status text NOT NULL DEFAULT 'new'
        CHECK (status IN ('new', 'triaged', 'planned', 'in_progress', 'resolved', 'wont_fix', 'duplicate')),
    severity text NOT NULL DEFAULT 'medium'
        CHECK (severity IN ('low', 'medium', 'high', 'critical')),
    duplicate_of uuid NULL REFERENCES public.feedback_items(id) ON DELETE SET NULL,
    linked_proposal_id uuid NULL REFERENCES public.feedback_proposals(id) ON DELETE SET NULL,
    admin_notes text NULL,
    public_reply text NULL,
    public_reply_at timestamptz NULL,
    ai_summary text NULL,
    ai_tags text[] NOT NULL DEFAULT '{}'::text[],
    ai_sentiment text NULL,
    ai_suggested_module text NULL,
    ai_suggested_severity text NULL,
    ai_cluster_key text NULL,
    ai_processed_at timestamptz NULL
);

CREATE INDEX IF NOT EXISTS idx_feedback_items_user_created
    ON public.feedback_items (user_id, created_at DESC)
    WHERE user_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_feedback_items_status_created
    ON public.feedback_items (status, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_feedback_items_module_created
    ON public.feedback_items (module, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_feedback_items_linked_proposal
    ON public.feedback_items (linked_proposal_id)
    WHERE linked_proposal_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS idx_feedback_items_duplicate_of
    ON public.feedback_items (duplicate_of)
    WHERE duplicate_of IS NOT NULL;

DROP TRIGGER IF EXISTS trg_touch_feedback_items_updated_at ON public.feedback_items;
CREATE TRIGGER trg_touch_feedback_items_updated_at
    BEFORE INSERT OR UPDATE ON public.feedback_items
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.feedback_items ENABLE ROW LEVEL SECURITY;

-- Column-level privacy: `admin_notes` is NEVER readable directly by `authenticated` or `anon`.
REVOKE ALL ON public.feedback_items FROM PUBLIC, anon, authenticated;
GRANT SELECT (
    id, created_at, updated_at, user_id, is_anonymous, allow_followup,
    allow_public_promotion, ai_consent, kind, module, platform, app_version,
    os_version, device_class, title, body, input_method, diagnostics_json,
    status, severity, duplicate_of, linked_proposal_id, public_reply,
    public_reply_at, ai_summary, ai_tags, ai_sentiment, ai_suggested_module,
    ai_suggested_severity, ai_cluster_key, ai_processed_at
) ON public.feedback_items TO authenticated;
GRANT DELETE ON public.feedback_items TO authenticated;

DROP POLICY IF EXISTS "Users select own feedback or admins select all" ON public.feedback_items;
CREATE POLICY "Users select own feedback or admins select all"
    ON public.feedback_items FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id OR (SELECT private.is_app_admin()));

DROP POLICY IF EXISTS "Users delete own feedback or admins delete" ON public.feedback_items;
CREATE POLICY "Users delete own feedback or admins delete"
    ON public.feedback_items FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id OR (SELECT private.is_app_admin()));

-- ============================================================================
-- 5. Feedback Attachments Metadata (`public.feedback_attachments`)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.feedback_attachments (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    feedback_id uuid NOT NULL REFERENCES public.feedback_items(id) ON DELETE CASCADE,
    kind text NOT NULL CHECK (kind IN ('screenshot', 'image', 'audio')),
    storage_provider text NOT NULL DEFAULT 'supabase',
    storage_path text NOT NULL,
    thumb_path text NULL,
    mime_type text NOT NULL,
    size_bytes int NOT NULL CHECK (size_bytes > 0 AND size_bytes <= 524288),
    width int NULL,
    height int NULL,
    duration_sec double precision NULL
        CHECK (duration_sec IS NULL OR (duration_sec > 0 AND duration_sec <= 65)),
    is_redacted boolean NOT NULL DEFAULT false,
    expires_at timestamptz NOT NULL,
    purged_at timestamptz NULL,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())
);

CREATE INDEX IF NOT EXISTS idx_feedback_attachments_feedback_id
    ON public.feedback_attachments (feedback_id);

CREATE INDEX IF NOT EXISTS idx_feedback_attachments_expires_unpurged
    ON public.feedback_attachments (expires_at)
    WHERE purged_at IS NULL;

ALTER TABLE public.feedback_attachments ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.feedback_attachments FROM PUBLIC, anon;
GRANT SELECT ON public.feedback_attachments TO authenticated;

DROP POLICY IF EXISTS "Users view own feedback attachments or admins view all" ON public.feedback_attachments;
CREATE POLICY "Users view own feedback attachments or admins view all"
    ON public.feedback_attachments FOR SELECT
    TO authenticated
    USING (
        (SELECT private.is_app_admin())
        OR EXISTS (
            SELECT 1 FROM public.feedback_items fi
            WHERE fi.id = feedback_attachments.feedback_id
              AND fi.user_id = (SELECT auth.uid())
        )
    );

-- ============================================================================
-- 6. Private Storage Bucket `feedback-attachments`
-- ============================================================================

INSERT INTO storage.buckets (id, name, public, file_size_limit, allowed_mime_types)
VALUES (
    'feedback-attachments',
    'feedback-attachments',
    false,
    524288,
    ARRAY[
        'image/jpeg',
        'image/webp',
        'audio/mp4',
        'audio/aac',
        'audio/m4a',
        'audio/x-m4a',
        'audio/ogg',
        'audio/webm'
    ]
)
ON CONFLICT (id) DO UPDATE SET
    public = EXCLUDED.public,
    file_size_limit = EXCLUDED.file_size_limit,
    allowed_mime_types = EXCLUDED.allowed_mime_types;

-- Admins can read objects if needed; normal client uploads/downloads use short-lived Signed URLs
DROP POLICY IF EXISTS "Admins can select feedback attachments storage" ON storage.objects;
CREATE POLICY "Admins can select feedback attachments storage"
    ON storage.objects FOR SELECT
    TO authenticated
    USING (
        bucket_id = 'feedback-attachments'
        AND (SELECT private.is_app_admin())
    );

-- ============================================================================
-- 7. Daily `pg_cron` Retention & Hygiene Function
-- ============================================================================

CREATE OR REPLACE FUNCTION public.prune_expired_feedback_records()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = ''
AS $$
BEGIN
    -- Prune rate-limit window entries older than 24 hours
    DELETE FROM private.feedback_rate_limits
    WHERE created_at < timezone('utc'::text, now()) - INTERVAL '24 hours';

    -- Tighten image TTL to max 90 days on closed/resolved items
    UPDATE public.feedback_attachments a
    SET expires_at = LEAST(a.expires_at, timezone('utc'::text, now()) + INTERVAL '90 days')
    FROM public.feedback_items f
    WHERE a.feedback_id = f.id
      AND a.purged_at IS NULL
      AND a.kind IN ('screenshot', 'image')
      AND f.status IN ('resolved', 'wont_fix', 'duplicate')
      AND a.expires_at > timezone('utc'::text, now()) + INTERVAL '90 days';
END;
$$;

REVOKE ALL ON FUNCTION public.prune_expired_feedback_records() FROM PUBLIC, anon, authenticated;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'cron') THEN
        IF NOT EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'feedback_hub_daily_hygiene') THEN
            PERFORM cron.schedule(
                'feedback_hub_daily_hygiene',
                '10 4 * * *',
                'SELECT public.prune_expired_feedback_records();'
            );
        END IF;
    END IF;
EXCEPTION
    WHEN undefined_table OR insufficient_privilege THEN
        NULL;
END $$;

COMMIT;
