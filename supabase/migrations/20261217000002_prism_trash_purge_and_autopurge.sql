-- Atomic Prism Trash Hard-Purge RPC + 30-Day Automatic Retention Cleanup (`pg_cron`)
-- Strictly enforces `is_deleted = true` and `user_id = auth.uid()` so active Vault items can NEVER be touched.

CREATE OR REPLACE FUNCTION public.purge_prism_trash(
    p_clip_ids uuid[] DEFAULT NULL,
    p_folder_ids uuid[] DEFAULT NULL,
    p_pin_ids uuid[] DEFAULT NULL,
    p_purge_all boolean DEFAULT false
)
RETURNS jsonb
LANGUAGE plpgsql
SECURITY INVOKER
SET search_path = public
AS $$
DECLARE
    v_user_id uuid := auth.uid();
    v_storage_paths text[] := ARRAY[]::text[];
    v_deleted_clips integer := 0;
    v_deleted_folders integer := 0;
    v_deleted_pins integer := 0;
BEGIN
    IF v_user_id IS NULL THEN
        RAISE EXCEPTION 'Authentication required to purge Prism Trash';
    END IF;

    IF p_purge_all THEN
        SELECT COALESCE(array_agg(storage_path) FILTER (WHERE storage_path IS NOT NULL AND storage_path <> ''), ARRAY[]::text[])
        INTO v_storage_paths
        FROM public.prism_clips
        WHERE user_id = v_user_id
          AND is_deleted = true;

        WITH deleted_c AS (
            DELETE FROM public.prism_clips
            WHERE user_id = v_user_id
              AND is_deleted = true
            RETURNING 1
        )
        SELECT count(*) INTO v_deleted_clips FROM deleted_c;

        WITH deleted_f AS (
            DELETE FROM public.prism_folders
            WHERE user_id = v_user_id
              AND is_deleted = true
            RETURNING 1
        )
        SELECT count(*) INTO v_deleted_folders FROM deleted_f;

        WITH deleted_p AS (
            DELETE FROM public.prism_pinned_sites
            WHERE user_id = v_user_id
              AND is_deleted = true
            RETURNING 1
        )
        SELECT count(*) INTO v_deleted_pins FROM deleted_p;
    ELSE
        IF p_clip_ids IS NOT NULL AND array_length(p_clip_ids, 1) > 0 THEN
            SELECT COALESCE(array_agg(storage_path) FILTER (WHERE storage_path IS NOT NULL AND storage_path <> ''), ARRAY[]::text[])
            INTO v_storage_paths
            FROM public.prism_clips
            WHERE user_id = v_user_id
              AND is_deleted = true
              AND id = ANY(p_clip_ids);

            WITH deleted_c AS (
                DELETE FROM public.prism_clips
                WHERE user_id = v_user_id
                  AND is_deleted = true
                  AND id = ANY(p_clip_ids)
                RETURNING 1
            )
            SELECT count(*) INTO v_deleted_clips FROM deleted_c;
        END IF;

        IF p_folder_ids IS NOT NULL AND array_length(p_folder_ids, 1) > 0 THEN
            WITH deleted_f AS (
                DELETE FROM public.prism_folders
                WHERE user_id = v_user_id
                  AND is_deleted = true
                  AND id = ANY(p_folder_ids)
                RETURNING 1
            )
            SELECT count(*) INTO v_deleted_folders FROM deleted_f;
        END IF;

        IF p_pin_ids IS NOT NULL AND array_length(p_pin_ids, 1) > 0 THEN
            WITH deleted_p AS (
                DELETE FROM public.prism_pinned_sites
                WHERE user_id = v_user_id
                  AND is_deleted = true
                  AND id = ANY(p_pin_ids)
                RETURNING 1
            )
            SELECT count(*) INTO v_deleted_pins FROM deleted_p;
        END IF;
    END IF;

    RETURN jsonb_build_object(
        'deleted_clips', v_deleted_clips,
        'deleted_folders', v_deleted_folders,
        'deleted_pins', v_deleted_pins,
        'storage_paths', to_jsonb(COALESCE(v_storage_paths, ARRAY[]::text[]))
    );
END;
$$;

GRANT EXECUTE ON FUNCTION public.purge_prism_trash(uuid[], uuid[], uuid[], boolean) TO authenticated;

CREATE OR REPLACE FUNCTION public.auto_purge_expired_prism_trash()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = public
AS $$
BEGIN
    DELETE FROM public.prism_clips
    WHERE is_deleted = true
      AND updated_at < (now() - INTERVAL '30 days');

    DELETE FROM public.prism_folders
    WHERE is_deleted = true
      AND updated_at < (now() - INTERVAL '30 days');

    DELETE FROM public.prism_pinned_sites
    WHERE is_deleted = true
      AND updated_at < (now() - INTERVAL '30 days');
END;
$$;

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_cron')
       AND NOT EXISTS (SELECT 1 FROM cron.job WHERE jobname = 'daily-prism-trash-autopurge') THEN
        PERFORM cron.schedule(
            'daily-prism-trash-autopurge',
            '15 3 * * *',
            'SELECT public.auto_purge_expired_prism_trash()'
        );
    END IF;
END
$$;
