-- 0007: the remaining pieces of the full product.
--
--   plans                + replanned_items, replanned_at: the day as the phone replanned it when
--                          the user ran late or skipped something. items stays the morning plan,
--                          so plan accuracy is still measured against what was planned.
--   rule_level_history   why a task's level moved (learned, threshold, cancel, user). Written
--                        only by a trigger on task_rules; clients read their own.
--   connector_accounts   more providers: ics_feed (a calendar feed URL), json_api (a JSON
--                        endpoint the user points at), webhook (a service posts to us), mcp (an
--                        MCP server's tool), import (an uploaded export). One account per
--                        provider is no longer the rule, except Google Calendar.
--   connector_tokens     + endpoint, secret (feed URLs, API keys, webhook secret hashes). Still
--                        unreadable by every client role.
--   events               + connector_account_id: unlinking a connector removes what it brought.
--   export_jobs          a record of each export the user asked for.
--   embeddings           unique per source row, an HNSW index, and match_embeddings() for the
--                        guide's retrieval.

-- ---------------------------------------------------------------------------
-- Replanning
-- ---------------------------------------------------------------------------
alter table plans
    add column replanned_items jsonb,
    add column replanned_at    timestamptz,
    add constraint plans_replanned_is_array
        check (replanned_items is null or jsonb_typeof(replanned_items) = 'array');

-- ---------------------------------------------------------------------------
-- Level history
-- ---------------------------------------------------------------------------
create table rule_level_history (
    id          bigint generated always as identity primary key,
    user_id     uuid not null references auth.users (id) on delete cascade,
    rule_id     uuid not null,
    from_level  text check (from_level in ('suggest', 'ask_first', 'always')),
    to_level    text not null check (to_level in ('suggest', 'ask_first', 'always')),
    reason      text not null check (reason in ('learned', 'threshold', 'cancel', 'user')),
    at          timestamptz not null default now(),
    foreign key (user_id, rule_id) references task_rules (user_id, id) on delete cascade
);
create index on rule_level_history (user_id, rule_id, at);

create function level_rank(l text) returns int
language sql immutable parallel safe as $$
    select case l when 'suggest' then 0 when 'ask_first' then 1 when 'always' then 2 end;
$$;

-- Why the level moved, read from the row itself:
--   a new rule                                  learned (or user, for one added by hand)
--   a drop with a fresh lock                    cancel (the ladder drops a level and locks it)
--   the user changed the ceiling or edited it   user
--   a rise otherwise                            threshold (enough answers, high enough mean)
--   a drop otherwise                            user
create function write_rule_level_history() returns trigger
language plpgsql security definer set search_path = public as $$
declare why text;
begin
    if tg_op = 'INSERT' then
        why := case when new.source = 'user' then 'user' else 'learned' end;
        insert into rule_level_history (user_id, rule_id, from_level, to_level, reason)
        values (new.user_id, new.id, null, new.level, why);
        return new;
    end if;
    if new.level is not distinct from old.level then
        return new;
    end if;
    if level_rank(new.level) < level_rank(old.level)
       and new.locked_until is distinct from old.locked_until and new.locked_until > now() then
        why := 'cancel';
    elsif new.max_level is distinct from old.max_level
          or new.edited_at is distinct from old.edited_at then
        why := 'user';
    elsif level_rank(new.level) > level_rank(old.level) then
        why := 'threshold';
    else
        why := 'user';
    end if;
    insert into rule_level_history (user_id, rule_id, from_level, to_level, reason)
    values (new.user_id, new.id, old.level, new.level, why);
    return new;
end $$;

-- AFTER, so an upsert that changes nothing writes nothing (see consent_audit in 0002).
create trigger task_rules_level_history
    after insert or update of level on task_rules
    for each row execute function write_rule_level_history();

alter table rule_level_history enable row level security;
create policy rule_level_history_owner_read on rule_level_history for select to authenticated
    using (user_id = (select auth.uid()));
revoke insert, update, delete, truncate on rule_level_history from anon, authenticated;

-- ---------------------------------------------------------------------------
-- Connectors
-- ---------------------------------------------------------------------------
alter table connector_accounts drop constraint if exists connector_accounts_provider_check;
alter table connector_accounts add constraint connector_accounts_provider_valid
    check (provider in ('google_calendar', 'ics_feed', 'json_api', 'webhook', 'mcp', 'import'));

alter table connector_accounts drop constraint if exists connector_accounts_user_id_provider_key;
create unique index connector_accounts_one_google
    on connector_accounts (user_id) where provider = 'google_calendar';

-- config holds only what the owner may see (the feed's host, which fields to read, the MCP
-- tool's name). Anything secret goes to connector_tokens.
alter table connector_accounts
    add column config jsonb not null default '{}'::jsonb,
    add column last_error text check (length(last_error) <= 300),
    add constraint connector_accounts_config_small check (pg_column_size(config) <= 4096),
    add constraint connector_accounts_config_no_secrets
        check (not (config ?| array['token', 'secret', 'api_key', 'password', 'authorization', 'url']));

-- Where an account's data lands: calendars (ics_feed, an ICS import) into calendar_events under
-- calendar consent; everything else into events under connector_<provider> (categoryOf in
-- functions/_shared/connectors.ts).
alter table connector_tokens
    add column endpoint text check (endpoint is null or endpoint ~ '^https://'),
    add column secret   text;

alter table events add column connector_account_id uuid;
alter table events add constraint events_connector_fkey
    foreign key (user_id, connector_account_id) references connector_accounts (user_id, id)
    on delete cascade;
create index on events (connector_account_id) where connector_account_id is not null;

-- Turning a connector_<provider> category off removes what those connectors brought, like the
-- calendar (0006).
create function connector_consent_off() returns trigger
language plpgsql security definer set search_path = public as $$
begin
    if new.category like 'connector\_%' and not new.enabled then
        delete from events where user_id = new.user_id and category = new.category;
    end if;
    return new;
end $$;
create trigger consent_connector_off
    after insert or update on consent_settings
    for each row execute function connector_consent_off();

-- ---------------------------------------------------------------------------
-- Export jobs
-- ---------------------------------------------------------------------------
create table export_jobs (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    requested_at  timestamptz not null default now(),
    finished_at   timestamptz,
    client        text not null check (client in ('web', 'android', 'pc')),
    tables        integer check (tables >= 0),
    rows          integer check (rows >= 0),
    status        text not null default 'running' check (status in ('running', 'done', 'failed'))
);
create index on export_jobs (user_id, requested_at);
alter table export_jobs enable row level security;
create policy export_jobs_owner on export_jobs for all to authenticated
    using (user_id = (select auth.uid()))
    with check (user_id = (select auth.uid()));
revoke truncate on export_jobs from anon, authenticated;

-- ---------------------------------------------------------------------------
-- Retrieval for the guide
-- ---------------------------------------------------------------------------
-- Embeddings are made by the embed function (the key stays server-side); clients only read and
-- delete their own.
alter table embeddings add constraint embeddings_source_valid
    check (source in ('event', 'note', 'brief', 'document', 'timetable'));
alter table embeddings add constraint embeddings_content_small check (length(content) <= 4000);
-- Briefs and documents have uuid ids, so rows are keyed by source_ref (text) from here on.
alter table embeddings add column source_ref text check (length(source_ref) <= 200);
create unique index embeddings_one_per_source on embeddings (user_id, source, source_ref);
create index embeddings_hnsw on embeddings using hnsw (embedding vector_cosine_ops);
revoke insert, update on embeddings from anon, authenticated;

-- The k nearest of the caller's own embeddings. Security invoker: RLS applies, and the
-- explicit user filter keeps the plan from scanning other users' rows.
create function match_embeddings(query vector(1536), k int default 5)
returns table (source text, source_ref text, content text, similarity double precision)
language sql stable security invoker set search_path = public as $$
    select e.source, e.source_ref, e.content, 1 - (e.embedding <=> query)
    from embeddings e
    where e.user_id = (select auth.uid()) and e.embedding is not null
    order by e.embedding <=> query
    limit least(greatest(k, 1), 20);
$$;
revoke all on function match_embeddings(vector, int) from public, anon;
grant execute on function match_embeddings(vector, int) to authenticated;
