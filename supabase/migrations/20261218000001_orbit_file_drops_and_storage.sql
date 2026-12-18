-- ============================================================================
-- Orbit Constellation Upgrade: File Drops (`orbit_drops`) & Ephemeral Bucket
-- ============================================================================

-- 1. Extend `drop_type` check constraint to include 'file'
ALTER TABLE public.orbit_drops
    DROP CONSTRAINT IF EXISTS orbit_drops_drop_type_check;

ALTER TABLE public.orbit_drops
    ADD CONSTRAINT orbit_drops_drop_type_check
    CHECK (drop_type IN ('prism_beam', 'clipboard_text', 'link', 'quick_note', 'file'));

-- 2. Add file & hybrid transport metadata columns idempotently
ALTER TABLE public.orbit_drops
    ADD COLUMN IF NOT EXISTS file_name text,
    ADD COLUMN IF NOT EXISTS file_size bigint,
    ADD COLUMN IF NOT EXISTS mime_type text,
    ADD COLUMN IF NOT EXISTS storage_path text,
    ADD COLUMN IF NOT EXISTS lan_token text,
    ADD COLUMN IF NOT EXISTS transport text NOT NULL DEFAULT 'cloud';

ALTER TABLE public.orbit_drops
    DROP CONSTRAINT IF EXISTS orbit_drops_transport_check;

ALTER TABLE public.orbit_drops
    ADD CONSTRAINT orbit_drops_transport_check
    CHECK (transport IN ('lan', 'cloud', 'hybrid'));

-- 3. Private Storage bucket `orbit-drops` (25 MiB per-file limit, auto-deleted on consume/expiry)
INSERT INTO storage.buckets (id, name, public, file_size_limit)
VALUES ('orbit-drops', 'orbit-drops', false, 26214400)
ON CONFLICT (id) DO UPDATE SET
    public = EXCLUDED.public,
    file_size_limit = EXCLUDED.file_size_limit;

DROP POLICY IF EXISTS "Users can upload own orbit drops" ON storage.objects;
CREATE POLICY "Users can upload own orbit drops"
    ON storage.objects FOR INSERT
    TO authenticated
    WITH CHECK (
        bucket_id = 'orbit-drops'
        AND (SELECT auth.uid())::text = (storage.foldername(name))[1]
    );

DROP POLICY IF EXISTS "Users can select own orbit drops" ON storage.objects;
CREATE POLICY "Users can select own orbit drops"
    ON storage.objects FOR SELECT
    TO authenticated
    USING (
        bucket_id = 'orbit-drops'
        AND (SELECT auth.uid())::text = (storage.foldername(name))[1]
    );

DROP POLICY IF EXISTS "Users can update own orbit drops" ON storage.objects;
CREATE POLICY "Users can update own orbit drops"
    ON storage.objects FOR UPDATE
    TO authenticated
    USING (
        bucket_id = 'orbit-drops'
        AND (SELECT auth.uid())::text = (storage.foldername(name))[1]
    );

DROP POLICY IF EXISTS "Users can delete own orbit drops" ON storage.objects;
CREATE POLICY "Users can delete own orbit drops"
    ON storage.objects FOR DELETE
    TO authenticated
    USING (
        bucket_id = 'orbit-drops'
        AND (SELECT auth.uid())::text = (storage.foldername(name))[1]
    );
