-- Scheduled jobs (full product). Run once in the SQL editor after the functions are deployed.
-- Not a migration: it needs the project's URL and the cron secret, which are kept in Vault,
-- never in this file. First store them (values from the Supabase dashboard; CRON_SECRET is any
-- long random string, set as the same Edge Function secret):
--
--   select vault.create_secret('https://YOUR-PROJECT.supabase.co', 'project_url');
--   select vault.create_secret('<the CRON_SECRET value>', 'cron_secret');
--
-- Needs the pg_cron and pg_net extensions (Database -> Extensions).

create extension if not exists pg_cron;
create extension if not exists pg_net;

create or replace function public.call_function(name text) returns void
language plpgsql security definer set search_path = public as $$
declare base text; secret text;
begin
    select decrypted_secret into base from vault.decrypted_secrets where name = 'project_url';
    select decrypted_secret into secret from vault.decrypted_secrets where name = 'cron_secret';
    perform net.http_post(
        url := base || '/functions/v1/' || name,
        headers := jsonb_build_object('content-type', 'application/json', 'x-cron-secret', secret),
        body := '{}'::jsonb
    );
end $$;
revoke all on function public.call_function(text) from public, anon, authenticated;

-- Each user's briefs arrive in the hour they chose (user_settings); the function checks the hour.
select cron.schedule('briefs-hourly', '2 * * * *', $$select public.call_function('brief')$$);
-- Linked calendars.
select cron.schedule('calendar-sync', '*/30 * * * *', $$select public.call_function('calendar-sync')$$);
-- Triggers nobody picked up are closed as expired, so the log never shows them waiting forever.
select cron.schedule('expire-triggers', '*/5 * * * *', $$
    update public.device_triggers set outcome = 'expired', done_at = now()
    where done_at is null and expires_at < now()
$$);
-- Calendar feeds, JSON endpoints and MCP tools the user linked (connector-pull checks consent).
select cron.schedule('connector-pull', '*/30 * * * *', $$select public.call_function('connector-pull')$$);
-- The guide's retrieval memory (only does anything once EMBEDDING_* secrets are set).
select cron.schedule('embed-hourly', '17 * * * *', $$select public.call_function('embed')$$);
