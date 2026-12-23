-- Migration: 20261223000001_poesis_literary_studio.sql
-- Description:
--   Create `public.poesis_collections` and `public.poesis_entries` for Poesis (`PERSONAL LOG // FOLIO`)
--   across iOS, macOS, Android, Windows 11 (WinUI 3), watchOS, and Wear OS.
--   Lean Egress guarantees:
--     * ZERO supabase_realtime publication membership (no WALRUS CPU churn or idle WS broadcast).
--     * Compact precomputed `excerpt` for smartwatch list syncs without downloading `body`.
--     * Minimal B-Tree indexes (`updated_at` watermark delta sync + partial active `written_at`).
--     * Initplan-safe RLS policies using `(SELECT auth.uid()) = user_id`.
--     * Automated 30-day soft-delete purge via `pg_cron` (when available).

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
-- 2. Table: `public.poesis_collections` (Notebooks / Anthologies / Volumes)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.poesis_collections (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    title text NOT NULL DEFAULT 'Untitled Collection',
    description text NOT NULL DEFAULT '',
    icon text NOT NULL DEFAULT 'book.closed',
    color_hex text NOT NULL DEFAULT '#A78BFA',
    sort_order integer NOT NULL DEFAULT 0,
    is_deleted boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())
);

CREATE INDEX IF NOT EXISTS idx_poesis_collections_user_updated
    ON public.poesis_collections (user_id, updated_at DESC);

DROP TRIGGER IF EXISTS trg_touch_poesis_collections_updated_at ON public.poesis_collections;
CREATE TRIGGER trg_touch_poesis_collections_updated_at
    BEFORE INSERT OR UPDATE ON public.poesis_collections
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

-- ============================================================================
-- 3. Table: `public.poesis_entries` (Poems, Prose, Literary Essays, Journal)
-- ============================================================================

CREATE TABLE IF NOT EXISTS public.poesis_entries (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    collection_id uuid REFERENCES public.poesis_collections(id) ON DELETE SET NULL,
    entry_kind text NOT NULL DEFAULT 'poem'
        CHECK (entry_kind IN ('poem', 'prose', 'journal')),
    title text NOT NULL DEFAULT '',
    subtitle text NOT NULL DEFAULT '',
    body text NOT NULL DEFAULT '',
    excerpt text NOT NULL DEFAULT '',
    language text NOT NULL DEFAULT 'ro'
        CHECK (language IN ('ro', 'en', 'mixed')),
    mood text,
    tags text[] NOT NULL DEFAULT '{}'::text[],
    style_json jsonb NOT NULL DEFAULT '{}'::jsonb,
    context_meta jsonb,
    source_tagdos_note_id uuid REFERENCES public.tagdos_quick_notes(id) ON DELETE SET NULL,
    source_prism_clip_id uuid REFERENCES public.prism_clips(id) ON DELETE SET NULL,
    word_count integer NOT NULL DEFAULT 0,
    stanza_count integer NOT NULL DEFAULT 0,
    is_pinned boolean NOT NULL DEFAULT false,
    is_favorite boolean NOT NULL DEFAULT false,
    is_veiled boolean NOT NULL DEFAULT false,
    is_draft boolean NOT NULL DEFAULT false,
    is_deleted boolean NOT NULL DEFAULT false,
    written_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now())
);

CREATE INDEX IF NOT EXISTS idx_poesis_entries_user_updated
    ON public.poesis_entries (user_id, updated_at DESC);

CREATE INDEX IF NOT EXISTS idx_poesis_entries_user_written_active
    ON public.poesis_entries (user_id, written_at DESC)
    WHERE NOT is_deleted;

DROP TRIGGER IF EXISTS trg_touch_poesis_entries_updated_at ON public.poesis_entries;
CREATE TRIGGER trg_touch_poesis_entries_updated_at
    BEFORE INSERT OR UPDATE ON public.poesis_entries
    FOR EACH ROW
    EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

-- ============================================================================
-- 4. Initplan-Safe Row Level Security & Grants
-- ============================================================================

ALTER TABLE public.poesis_collections ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.poesis_entries ENABLE ROW LEVEL SECURITY;

-- poesis_collections policies
DROP POLICY IF EXISTS "poesis_collections_select_own" ON public.poesis_collections;
CREATE POLICY "poesis_collections_select_own"
    ON public.poesis_collections
    FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_collections_insert_own" ON public.poesis_collections;
CREATE POLICY "poesis_collections_insert_own"
    ON public.poesis_collections
    FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_collections_update_own" ON public.poesis_collections;
CREATE POLICY "poesis_collections_update_own"
    ON public.poesis_collections
    FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_collections_delete_own" ON public.poesis_collections;
CREATE POLICY "poesis_collections_delete_own"
    ON public.poesis_collections
    FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

-- poesis_entries policies
DROP POLICY IF EXISTS "poesis_entries_select_own" ON public.poesis_entries;
CREATE POLICY "poesis_entries_select_own"
    ON public.poesis_entries
    FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_entries_insert_own" ON public.poesis_entries;
CREATE POLICY "poesis_entries_insert_own"
    ON public.poesis_entries
    FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_entries_update_own" ON public.poesis_entries;
CREATE POLICY "poesis_entries_update_own"
    ON public.poesis_entries
    FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "poesis_entries_delete_own" ON public.poesis_entries;
CREATE POLICY "poesis_entries_delete_own"
    ON public.poesis_entries
    FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

GRANT SELECT, INSERT, UPDATE, DELETE ON public.poesis_collections TO authenticated;
GRANT SELECT, INSERT, UPDATE, DELETE ON public.poesis_entries TO authenticated;

-- Intentionally DO NOT add `poesis_collections` or `poesis_entries` to `supabase_realtime`.

-- ============================================================================
-- 5. Server-Side 30-Day Soft-Delete Purge (`pg_cron` safe)
-- ============================================================================

CREATE OR REPLACE FUNCTION public.prune_deleted_poesis_records()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path TO 'public'
AS $$
BEGIN
    DELETE FROM public.poesis_entries
    WHERE is_deleted = true
      AND updated_at < timezone('utc'::text, now()) - interval '30 days';

    DELETE FROM public.poesis_collections
    WHERE is_deleted = true
      AND updated_at < timezone('utc'::text, now()) - interval '30 days';
END;
$$;

REVOKE ALL ON FUNCTION public.prune_deleted_poesis_records() FROM PUBLIC, anon, authenticated;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_cron') THEN
        IF EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'prune_deleted_poesis_records_daily') THEN
            PERFORM cron.unschedule('prune_deleted_poesis_records_daily');
        END IF;
        PERFORM cron.schedule(
            'prune_deleted_poesis_records_daily',
            '15 3 * * *',
            'SELECT public.prune_deleted_poesis_records();'
        );
    END IF;
END;
$$;

COMMIT;
