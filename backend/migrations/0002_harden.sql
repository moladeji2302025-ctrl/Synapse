-- Synapse 0002: hardening after the schema review.
-- Requires Postgres 15+ (column-list ON DELETE SET NULL). Supabase projects run 15 or later.
-- Written for an empty database: events.category is NOT NULL with no default, so applying this
-- to a database that already holds events needs a backfill first.
--
-- What changes:
--   1. Owner-scoped foreign keys: a row can only reference rows of the same user.
--   2. Consent enforced in the database: an event insert is refused unless the user has that
--      category switched on.
--   3. consent_audit is written by a trigger and is append-only for every client.
--   4. Policies use (select auth.uid()) so it is evaluated once per query, and apply only to
--      the authenticated role.
--   5. user_id indexes where the table had none, plus indexes behind the new foreign keys.
--   6. Consent categories are a fixed list (typing and screen_content are removed; the
--      standing rules forbid the first and put the second under a later, separate consent).
--   7. Event types are a fixed list ('input' becomes 'presence': idle or active, never keys).
--      'web' is dropped: no consent category covers it. 'interruption' (Do Not Disturb and
--      ringer changes, category interruption_settings) is added for the FYP's task learner.
--   8. events.client_event_id makes uploads idempotent.
-- Still no admin bypass of any kind.

-- ---------------------------------------------------------------------------
-- 6. Consent categories. connector_<name> is open-ended (one per linked service).
-- ---------------------------------------------------------------------------
create function consent_category_valid(c text) returns boolean
language sql immutable parallel safe as $$
    select c = any (array[
        'app_use','screen_state','device_power','notifications_meta','notifications_text',
        'location','nearby_devices','movement','media','alarms','installed_apps','call_sms_meta',
        'interruption_settings',
        'pc_active_window','pc_power_state','pc_presence','pc_programs','pc_files',
        'pc_network_devices','pc_media','pc_av_in_use',
        'calendar','screen_companion'
    ]) or c ~ '^connector_[a-z0-9_]{1,40}$';
$$;

-- Nothing may exist under a category that is no longer allowed.
delete from consent_settings where not consent_category_valid(category);
delete from consent_audit    where not consent_category_valid(category);

alter table consent_settings
    add constraint consent_settings_category_valid check (consent_category_valid(category));
alter table consent_audit
    add constraint consent_audit_category_valid check (consent_category_valid(category));

-- ---------------------------------------------------------------------------
-- 1. Owner-scoped foreign keys.
-- ---------------------------------------------------------------------------
alter table devices  add constraint devices_user_id_id_key  unique (user_id, id);
alter table entities add constraint entities_user_id_id_key unique (user_id, id);
alter table rhythms  add constraint rhythms_user_id_id_key  unique (user_id, id);

alter table events      drop constraint events_device_id_fkey;
alter table edges       drop constraint edges_src_fkey;
alter table edges       drop constraint edges_dst_fkey;
alter table suggestions drop constraint suggestions_rhythm_id_fkey;

-- MATCH SIMPLE: a null device_id skips the check, so events without a device remain valid.
-- Deleting a device clears only device_id, never user_id.
alter table events
    add constraint events_device_fkey
    foreign key (user_id, device_id) references devices (user_id, id)
    on delete set null (device_id);

alter table edges
    add constraint edges_src_fkey
    foreign key (user_id, src) references entities (user_id, id) on delete cascade,
    add constraint edges_dst_fkey
    foreign key (user_id, dst) references entities (user_id, id) on delete cascade;

alter table suggestions
    add constraint suggestions_rhythm_fkey
    foreign key (user_id, rhythm_id) references rhythms (user_id, id) on delete cascade;

-- ---------------------------------------------------------------------------
-- 2 + 7. Events carry the consent category they were captured under, and a fixed type list.
-- ---------------------------------------------------------------------------
alter table events add column category text not null;

alter table events
    add constraint events_category_valid check (consent_category_valid(category)),
    add constraint events_type_valid check (type in (
        'app_open','app_use','screen','presence','power','place','movement','nearby',
        'notification','call_sms','alarm','installed_app','program','file','media',
        'av_in_use','calendar','connector','interruption'
    )),
    -- Notification text exists only under its own opt-in.
    add constraint events_notification_text_gate
        check (category = 'notifications_text' or not (payload ? 'text')),
    -- Defence in depth: a payload may never carry these, whatever the client sends.
    add constraint events_payload_never_recorded
        check (not (payload ?| array['password','pin','passcode','cvv','card_number',
                                     'clipboard','typed_text','keystrokes']));

-- Security invoker on purpose: the lookup runs under the caller's RLS, so a user writing an
-- event for someone else gets the same refusal whether or not that person consented, and
-- cannot probe another user's consent through the error.
-- 8. Idempotent upload: the client gives each event an id when it is recorded, so a batch
-- retried after a dropped connection inserts nothing twice (upload uses ON CONFLICT DO NOTHING).
alter table events add column client_event_id uuid;
alter table events add constraint events_user_client_event_key unique (user_id, client_event_id);

create function enforce_event_consent() returns trigger
language plpgsql set search_path = public as $$
begin
    if not exists (
        select 1 from consent_settings
        where user_id = new.user_id and category = new.category and enabled
    ) then
        raise exception 'consent for category % is not enabled', new.category
            using errcode = 'check_violation';
    end if;
    return new;
end $$;

create trigger events_consent_gate
    before insert on events
    for each row execute function enforce_event_consent();

-- ---------------------------------------------------------------------------
-- 3. consent_audit: written only by a trigger on consent_settings.
-- ---------------------------------------------------------------------------
-- AFTER, not BEFORE: an upsert (insert ... on conflict do update, which supabase-js uses)
-- fires BEFORE INSERT triggers even when the row already exists. AFTER triggers fire only
-- for what actually happened, so each real change writes exactly one audit row.
create function write_consent_audit() returns trigger
language plpgsql security definer set search_path = public as $$
begin
    if tg_op = 'INSERT' or new.enabled is distinct from old.enabled then
        insert into consent_audit (user_id, category, enabled)
        values (new.user_id, new.category, new.enabled);
    end if;
    return null;
end $$;

create trigger consent_settings_audit
    after insert or update on consent_settings
    for each row execute function write_consent_audit();

create function touch_consent_updated_at() returns trigger
language plpgsql set search_path = public as $$
begin
    new.updated_at := now();
    return new;
end $$;

create trigger consent_settings_touch
    before update on consent_settings
    for each row execute function touch_consent_updated_at();

-- A user can switch consent off and on, but never edit or erase the history of doing so.
-- (Deleting the whole account still cascades; that is the user's own delete-everything right.)
revoke insert, update, delete on consent_audit from anon, authenticated;

-- TRUNCATE ignores row-level security, and Supabase's default grants give it to the client
-- roles. The API cannot issue it, but a direct connection could, so take it away here and
-- for tables created later.
revoke truncate on all tables in schema public from anon, authenticated;
alter default privileges for role postgres in schema public
    revoke truncate on tables from anon, authenticated;

-- ---------------------------------------------------------------------------
-- 4. Policies: (select auth.uid()), authenticated role only.
-- ---------------------------------------------------------------------------
do $$
declare t text;
begin
  foreach t in array array['devices','consent_settings','consent_audit','events',
                           'entities','edges','rhythms','suggestions','plans','embeddings']
  loop
    execute format('drop policy %I on %I;', t || '_owner', t);
  end loop;

  foreach t in array array['devices','consent_settings','events','entities','edges',
                           'rhythms','suggestions','plans','embeddings']
  loop
    execute format($p$create policy %1$s_owner on %1$I for all to authenticated
                       using (user_id = (select auth.uid()))
                       with check (user_id = (select auth.uid()));$p$, t);
  end loop;
end $$;

-- Audit rows are readable by their owner and nothing else.
create policy consent_audit_owner_read on consent_audit for select to authenticated
    using (user_id = (select auth.uid()));

-- ---------------------------------------------------------------------------
-- 5. Indexes. plans and consent_settings are already covered by their unique/primary keys.
-- ---------------------------------------------------------------------------
create index on devices (user_id);
create index on consent_audit (user_id, at desc);
create index on suggestions (user_id, status);
create index on suggestions (user_id, rhythm_id);
create index on embeddings (user_id);
create index on events (user_id, device_id);
create index on edges (user_id, dst);
