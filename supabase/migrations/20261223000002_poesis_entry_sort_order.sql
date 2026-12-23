-- Add persistent cross-device sort_order (fractional indexing) to poesis_entries
-- Zero Realtime, zero extra indexes needed for small personal archives.

ALTER TABLE public.poesis_entries
    ADD COLUMN IF NOT EXISTS sort_order double precision;
