-- Migration: 20261210000001_loreen_custom_scripts.sql
-- Description: Store per-user compact delta overrides for Loreen Glyph Studio with hardened RLS.
-- Zero Storage egress: only modified glyphs (normalized 0..1000 polylines) are synced as JSONB;
-- clients compile deterministic TTF binaries locally on top of bundled Loreen-Regular.ttf.

create table if not exists public.user_loreen_scripts (
    user_id uuid primary key references auth.users(id) on delete cascade,
    is_active boolean not null default false,
    script_name text not null default 'My Script',
    version integer not null default 1,
    stroke_width integer not null default 33,
    overrides_json jsonb not null default '{}'::jsonb,
    updated_at timestamptz not null default now()
);

alter table public.user_loreen_scripts enable row level security;

revoke all on public.user_loreen_scripts from anon;
grant select, insert, update, delete on public.user_loreen_scripts to authenticated;

drop policy if exists "Users can select own user_loreen_scripts" on public.user_loreen_scripts;
create policy "Users can select own user_loreen_scripts" on public.user_loreen_scripts
    for select
    to authenticated
    using ((select auth.uid()) = user_id);

drop policy if exists "Users can insert own user_loreen_scripts" on public.user_loreen_scripts;
create policy "Users can insert own user_loreen_scripts" on public.user_loreen_scripts
    for insert
    to authenticated
    with check ((select auth.uid()) = user_id);

drop policy if exists "Users can update own user_loreen_scripts" on public.user_loreen_scripts;
create policy "Users can update own user_loreen_scripts" on public.user_loreen_scripts
    for update
    to authenticated
    using ((select auth.uid()) = user_id)
    with check ((select auth.uid()) = user_id);

drop policy if exists "Users can delete own user_loreen_scripts" on public.user_loreen_scripts;
create policy "Users can delete own user_loreen_scripts" on public.user_loreen_scripts
    for delete
    to authenticated
    using ((select auth.uid()) = user_id);
