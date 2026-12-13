-- Migration: 20261213000001_orbit_constellation_m1.sql
-- Description:
--   Orbit Constellation Milestone 1:
--   1. `public.orbit_devices` — Fleet device registry (6 core native platforms:
--      iOS, Android, macOS, Windows 11, watchOS, Wear OS) with push token metadata (M2-ready),
--      opt-in capabilities, battery & state tracking.
--   2. `public.orbit_drops` — Ephemeral 24-hour continuity inbox (Prism Beam, Clipboard Drop,
--      Link, Quick Note) for sleeping/offline targets; never stores transient OS commands.
--   3. Strict initplan-safe RLS, composite indexes, `updated_at` trigger, `supabase_realtime`
--      publication membership, and hourly `pg_cron` expiration cleanup.

BEGIN;

-- ============================================================================
-- 1. Ensure Monotonic UTC `updated_at` Trigger Function Exists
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
-- 2. Table: `public.orbit_devices`
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.orbit_devices (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    device_key text NOT NULL,
    display_name text NOT NULL,
    platform text NOT NULL
        CHECK (platform IN ('ios', 'android', 'macos', 'windows', 'watchos', 'wearos')),
    form_factor text NOT NULL
        CHECK (form_factor IN ('phone', 'foldable', 'desktop', 'watch')),
    push_provider text NOT NULL DEFAULT 'none'
        CHECK (push_provider IN ('apns', 'fcm', 'none')),
    push_token text,
    push_env text NOT NULL DEFAULT 'production'
        CHECK (push_env IN ('sandbox', 'production')),
    apns_topic text,
    live_activity_token text,
    capabilities jsonb NOT NULL DEFAULT '{}'::jsonb,
    last_battery_pct smallint
        CHECK (last_battery_pct IS NULL OR (last_battery_pct >= 0 AND last_battery_pct <= 100)),
    last_battery_state text
        CHECK (last_battery_state IS NULL OR last_battery_state IN ('charging', 'full', 'unplugged', 'unknown')),
    last_state text NOT NULL DEFAULT 'offline'
        CHECK (last_state IN ('active', 'idle', 'locked', 'background', 'offline')),
    last_active_module text,
    last_seen_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    CONSTRAINT uq_orbit_devices_user_device_key UNIQUE (user_id, device_key)
);

CREATE INDEX IF NOT EXISTS idx_orbit_devices_user_last_seen
    ON public.orbit_devices (user_id, last_seen_at DESC);

DROP TRIGGER IF EXISTS trg_touch_orbit_devices_updated_at ON public.orbit_devices;
CREATE TRIGGER trg_touch_orbit_devices_updated_at
    BEFORE INSERT OR UPDATE ON public.orbit_devices
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.orbit_devices ENABLE ROW LEVEL SECURITY;

REVOKE ALL ON public.orbit_devices FROM anon;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.orbit_devices TO authenticated;

DROP POLICY IF EXISTS "Users can select own orbit_devices" ON public.orbit_devices;
CREATE POLICY "Users can select own orbit_devices"
    ON public.orbit_devices FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can insert own orbit_devices" ON public.orbit_devices;
CREATE POLICY "Users can insert own orbit_devices"
    ON public.orbit_devices FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can update own orbit_devices" ON public.orbit_devices;
CREATE POLICY "Users can update own orbit_devices"
    ON public.orbit_devices FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can delete own orbit_devices" ON public.orbit_devices;
CREATE POLICY "Users can delete own orbit_devices"
    ON public.orbit_devices FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

-- ============================================================================
-- 3. Table: `public.orbit_drops` (24h Ephemeral Continuity Inbox)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.orbit_drops (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    source_device_key text NOT NULL,
    source_device_name text NOT NULL,
    target_device_key text,
    drop_type text NOT NULL
        CHECK (drop_type IN ('prism_beam', 'clipboard_text', 'link', 'quick_note')),
    title text,
    url text,
    content_text text,
    is_consumed boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    expires_at timestamptz NOT NULL DEFAULT (timezone('utc'::text, now()) + interval '24 hours')
);

CREATE INDEX IF NOT EXISTS idx_orbit_drops_user_active
    ON public.orbit_drops (user_id, is_consumed, created_at DESC);

CREATE INDEX IF NOT EXISTS idx_orbit_drops_expires_at
    ON public.orbit_drops (expires_at);

ALTER TABLE public.orbit_drops ENABLE ROW LEVEL SECURITY;

REVOKE ALL ON public.orbit_drops FROM anon;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.orbit_drops TO authenticated;

DROP POLICY IF EXISTS "Users can select own orbit_drops" ON public.orbit_drops;
CREATE POLICY "Users can select own orbit_drops"
    ON public.orbit_drops FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can insert own orbit_drops" ON public.orbit_drops;
CREATE POLICY "Users can insert own orbit_drops"
    ON public.orbit_drops FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can update own orbit_drops" ON public.orbit_drops;
CREATE POLICY "Users can update own orbit_drops"
    ON public.orbit_drops FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "Users can delete own orbit_drops" ON public.orbit_drops;
CREATE POLICY "Users can delete own orbit_drops"
    ON public.orbit_drops FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

-- ============================================================================
-- 4. Realtime Publication Membership (Idempotent)
-- ============================================================================

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_publication_tables
        WHERE pubname = 'supabase_realtime' AND schemaname = 'public' AND tablename = 'orbit_devices'
    ) THEN
        ALTER PUBLICATION supabase_realtime ADD TABLE public.orbit_devices;
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM pg_publication_tables
        WHERE pubname = 'supabase_realtime' AND schemaname = 'public' AND tablename = 'orbit_drops'
    ) THEN
        ALTER PUBLICATION supabase_realtime ADD TABLE public.orbit_drops;
    END IF;
END $$;

-- ============================================================================
-- 5. Hourly `pg_cron` Cleanup for Expired `orbit_drops`
-- ============================================================================

CREATE OR REPLACE FUNCTION public.prune_expired_orbit_drops()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path TO 'public'
AS $$
BEGIN
    DELETE FROM public.orbit_drops
    WHERE expires_at < timezone('utc'::text, now());
END;
$$;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'cron') THEN
        IF NOT EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'orbit_drops_prune_expired') THEN
            PERFORM cron.schedule(
                'orbit_drops_prune_expired',
                '15 * * * *',
                'SELECT public.prune_expired_orbit_drops();'
            );
        END IF;
    END IF;
EXCEPTION
    WHEN undefined_table OR insufficient_privilege THEN
        NULL;
END $$;

COMMIT;
