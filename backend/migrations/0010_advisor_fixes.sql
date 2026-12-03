-- 0010: fixes from Supabase's security advisor after the first deployment.
--
--   Trigger functions that run as their owner (security definer) were callable over
--   /rest/v1/rpc by default grants. Postgres refuses to run a trigger function outside a
--   trigger, so nothing could be done with them, but no client role should hold EXECUTE.
--   The pure check functions get a fixed, empty search_path (only pg_catalog), so no caller
--   can shadow an operator they use.
--
-- Left as it is: pgvector stays in public. match_embeddings runs with search_path = public and
-- needs the vector type and the <=> operator there.

revoke execute on function calendar_consent_off()     from public, anon, authenticated;
revoke execute on function connector_consent_off()    from public, anon, authenticated;
revoke execute on function write_consent_audit()      from public, anon, authenticated;
revoke execute on function write_rule_level_history() from public, anon, authenticated;

alter function consent_category_valid(text)       set search_path = '';
alter function action_valid(text)                 set search_path = '';
alter function params_safe(jsonb)                 set search_path = '';
alter function message_params_valid(text, jsonb)  set search_path = '';
alter function level_rank(text)                   set search_path = '';
