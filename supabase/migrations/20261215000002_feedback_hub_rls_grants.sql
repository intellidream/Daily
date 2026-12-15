-- Migration: 20261215000002_feedback_hub_rls_grants.sql
-- Fix 42501 "permission denied for function is_app_admin" when authenticated users
-- evaluate RLS policies on feedback_items, feedback_attachments, and feedback_proposals.
-- Note: `private` schema is not exposed in PostgREST, and all tables in `private`
-- plus `public.app_admins` remain fully revoked from authenticated/anon/PUBLIC.

GRANT USAGE ON SCHEMA private TO authenticated;
GRANT EXECUTE ON FUNCTION private.is_app_admin() TO authenticated;
