-- Hierarchical Safari-style folders for Prism Vault (`public.prism_folders` + additive `folder_id` on `public.prism_clips`)
-- Strictly additive: existing `prism_clips` rows retain `folder_id = NULL` ("Unfiled") with zero data loss.

CREATE TABLE IF NOT EXISTS public.prism_folders (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
    parent_id uuid REFERENCES public.prism_folders(id) ON DELETE SET NULL,
    name text NOT NULL DEFAULT 'New Folder',
    color_hex text NOT NULL DEFAULT '#0A84FF',
    sort_order integer NOT NULL DEFAULT 0,
    is_deleted boolean NOT NULL DEFAULT false,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS idx_prism_folders_user_parent_active
    ON public.prism_folders (user_id, parent_id, sort_order, updated_at DESC)
    WHERE NOT is_deleted;

CREATE INDEX IF NOT EXISTS idx_prism_folders_parent_id
    ON public.prism_folders (parent_id)
    WHERE NOT is_deleted;

DROP TRIGGER IF EXISTS trg_touch_prism_folders_updated_at ON public.prism_folders;
CREATE TRIGGER trg_touch_prism_folders_updated_at
    BEFORE UPDATE ON public.prism_folders
    FOR EACH ROW EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.prism_clips
    ADD COLUMN IF NOT EXISTS folder_id uuid REFERENCES public.prism_folders(id) ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS idx_prism_clips_user_folder_active
    ON public.prism_clips (user_id, folder_id, updated_at DESC)
    WHERE NOT is_deleted;

ALTER TABLE public.prism_folders ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS "prism_folders_select_own" ON public.prism_folders;
CREATE POLICY "prism_folders_select_own"
    ON public.prism_folders
    FOR SELECT
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "prism_folders_insert_own" ON public.prism_folders;
CREATE POLICY "prism_folders_insert_own"
    ON public.prism_folders
    FOR INSERT
    TO authenticated
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "prism_folders_update_own" ON public.prism_folders;
CREATE POLICY "prism_folders_update_own"
    ON public.prism_folders
    FOR UPDATE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id)
    WITH CHECK ((SELECT auth.uid()) = user_id);

DROP POLICY IF EXISTS "prism_folders_delete_own" ON public.prism_folders;
CREATE POLICY "prism_folders_delete_own"
    ON public.prism_folders
    FOR DELETE
    TO authenticated
    USING ((SELECT auth.uid()) = user_id);

GRANT SELECT, INSERT, UPDATE, DELETE ON public.prism_folders TO authenticated;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_publication_tables
        WHERE pubname = 'supabase_realtime'
          AND schemaname = 'public'
          AND tablename = 'prism_folders'
    ) THEN
        ALTER PUBLICATION supabase_realtime ADD TABLE public.prism_folders;
    END IF;
END
$$;
