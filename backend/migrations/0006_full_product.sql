-- Synapse 0006 (full product): the wider action list, richer task conditions, edits made on
-- the web, and the tables behind the guide, documents, connectors and briefs.
--
--   action_valid()       one list of actions for task_rules and device_triggers: phone and PC
--                        actions through official interfaces. Never payments, never passwords,
--                        never an arbitrary command.
--   task_rules           + target_device_id (null = the device that learned it), params,
--                        condition (extra conditions beyond place/time/calendar, e.g. an event
--                        on another device), edited_at (set when the user changes the task
--                        away from the device that owns it; that device adopts the change).
--   routines             + edited_at, for the same reason.
--   documents            files the user gives the system (timetables, course outlines); the
--                        file itself is in Storage under <user id>/...
--   timetable_entries    classes read from a document or typed in.
--   connector_accounts   which external accounts are linked (Google Calendar). The tokens are in
--                        connector_tokens, which no client role can read: only Edge Functions
--                        with the service role.
--   calendar_events      events pulled from a linked calendar (needs calendar consent).
--   guide_messages       the guide chat.
--   briefs               the morning brief and the end-of-day report.

-- ---------------------------------------------------------------------------
-- Actions
-- ---------------------------------------------------------------------------
create function action_valid(a text) returns boolean
language sql immutable as $$
    select a in (
        -- phone
        'dnd_on', 'dnd_off', 'ringer_silent', 'ringer_vibrate', 'ringer_normal',
        'brightness', 'app_launch', 'alarm_set', 'timer_set', 'sms_schedule', 'email_draft',
        'call_start', 'media_pause', 'media_play',
        -- phone, extended (screen automation through accessibility): a message the user wrote,
        -- to the one recipient they chose
        'whatsapp_send', 'telegram_send',
        -- PC
        'pc_mute', 'pc_unmute', 'pc_volume', 'pc_wifi_on', 'pc_wifi_off',
        'pc_bluetooth_on', 'pc_bluetooth_off', 'pc_launch', 'pc_lock',
        'pc_media_pause', 'pc_media_play', 'pc_focus_assist_on', 'pc_focus_assist_off',
        'pc_open_file', 'pc_open_url'
    )
$$;

-- Keys that may never appear in an action's parameters.
create function params_safe(p jsonb) returns boolean
language sql immutable as $$
    select not (p ?| array['password', 'pin', 'passcode', 'cvv', 'card_number', 'command',
                           'script', 'shell', 'args', 'arguments', 'payment', 'amount'])
$$;

-- Tasks the user adds by hand (on the web or a device) are source 'user'.
alter table task_rules drop constraint if exists task_rules_source_check;
alter table task_rules add constraint task_rules_source_valid check (source in ('learned', 'seeded', 'user'));

alter table task_rules drop constraint if exists task_rules_action_check;
alter table task_rules
    add constraint task_rules_action_valid check (action_valid(action)),
    add column target_device_id uuid,
    add column params jsonb not null default '{}'::jsonb,
    add column condition jsonb not null default '{}'::jsonb,
    add column edited_at timestamptz,
    add constraint task_rules_params_safe check (params_safe(params)),
    add constraint task_rules_target_fkey
        foreign key (user_id, target_device_id) references devices (user_id, id)
        on delete set null (target_device_id);

alter table device_triggers drop constraint if exists device_triggers_action_check;
alter table device_triggers
    add constraint device_triggers_action_valid check (action_valid(action)),
    add constraint device_triggers_params_safe check (params_safe(params));

alter table routines add column edited_at timestamptz;

-- A message task names exactly one recipient and carries the user's own text, at most 1000
-- characters; nothing else can be sent.
create function message_params_valid(a text, p jsonb) returns boolean
language sql immutable as $$
    select a not in ('sms_schedule', 'whatsapp_send', 'telegram_send')
        -- coalesce: a missing key makes the test NULL, and a CHECK lets NULL through.
        or coalesce(jsonb_typeof(p->'to') = 'string' and length(p->>'to') between 3 and 64
            and jsonb_typeof(p->'text') = 'string' and length(p->>'text') between 1 and 1000, false)
$$;
alter table task_rules add constraint task_rules_message_valid check (message_params_valid(action, params));
alter table device_triggers add constraint device_triggers_message_valid check (message_params_valid(action, params));

-- New event types: devices connecting to the PC, removable drives, the weekly folder outline
-- (names only), and the screen companion's session notes (never frames).
alter table events drop constraint events_type_valid;
alter table events add constraint events_type_valid check (type in (
    'app_open','app_use','screen','presence','power','place','movement','nearby',
    'notification','call_sms','alarm','installed_app','program','file','media',
    'av_in_use','calendar','connector','interruption',
    'device','drives','folders','companion'
));

-- A scheduled message names one recipient the user typed and the text they wrote; a URL to
-- open must be http(s). Checked here so no client can store anything else.
alter table task_rules add constraint task_rules_url_safe
    check (action <> 'pc_open_url' or coalesce((params->>'url') ~ '^https?://', false));
alter table device_triggers add constraint device_triggers_url_safe
    check (action <> 'pc_open_url' or coalesce((params->>'url') ~ '^https?://', false));

-- ---------------------------------------------------------------------------
-- Documents and the timetable
-- ---------------------------------------------------------------------------
create table documents (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    name          text not null,
    kind          text not null default 'other' check (kind in ('timetable', 'course_outline', 'other')),
    storage_path  text not null,                     -- <user id>/<id>/<name>
    mime          text,
    size_bytes    bigint check (size_bytes between 0 and 20971520),
    status        text not null default 'uploaded' check (status in ('uploaded', 'reading', 'read', 'failed')),
    extracted     jsonb,
    created_at    timestamptz not null default now(),
    unique (user_id, id),
    check (storage_path like user_id::text || '/%')
);
create index on documents (user_id, created_at);

create table timetable_entries (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    document_id   uuid,
    title         text not null,
    code          text,
    weekday       smallint not null check (weekday between 1 and 7),
    start_time    time not null,
    end_time      time not null,
    location      text,
    kind          text not null default 'class' check (kind in ('class', 'lab', 'tutorial', 'exam', 'other')),
    active        boolean not null default true,
    created_at    timestamptz not null default now(),
    check (end_time > start_time),
    foreign key (user_id, document_id) references documents (user_id, id) on delete set null (document_id)
);
create index on timetable_entries (user_id, weekday);

-- ---------------------------------------------------------------------------
-- Connectors
-- ---------------------------------------------------------------------------
create table connector_accounts (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    provider      text not null check (provider in ('google_calendar')),
    account_label text,                              -- the account's email, shown to its owner
    status        text not null default 'linked' check (status in ('linked', 'error', 'revoked')),
    last_sync     timestamptz,
    created_at    timestamptz not null default now(),
    unique (user_id, provider),
    unique (user_id, id)
);

-- Tokens: RLS on with no policy, and every privilege revoked from client roles.
create table connector_tokens (
    account_id    uuid primary key references connector_accounts (id) on delete cascade,
    user_id       uuid not null references auth.users (id) on delete cascade,
    access_token  text,
    refresh_token text,
    expires_at    timestamptz,
    sync_token    text
);

create table calendar_events (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    account_id    uuid,
    external_id   text not null,
    title         text,
    starts_at     timestamptz not null,
    ends_at       timestamptz not null,
    all_day       boolean not null default false,
    location      text,
    busy          boolean not null default true,
    updated_at    timestamptz not null default now(),
    unique (user_id, account_id, external_id),
    check (ends_at >= starts_at),
    foreign key (user_id, account_id) references connector_accounts (user_id, id) on delete cascade
);
create index on calendar_events (user_id, starts_at);

-- Calendar events exist only while calendar consent is on, like any calendar event.
create function enforce_calendar_consent() returns trigger
language plpgsql set search_path = public as $$
begin
    if not exists (select 1 from consent_settings
                   where user_id = new.user_id and category = 'calendar' and enabled) then
        raise exception 'consent for category calendar is not enabled' using errcode = 'check_violation';
    end if;
    new.updated_at := now();
    return new;
end $$;
create trigger calendar_events_consent_gate
    before insert or update on calendar_events
    for each row execute function enforce_calendar_consent();

-- Turning calendar consent off removes what was pulled.
create function calendar_consent_off() returns trigger
language plpgsql security definer set search_path = public as $$
begin
    if new.category = 'calendar' and not new.enabled then
        delete from calendar_events where user_id = new.user_id;
    end if;
    return new;
end $$;
create trigger consent_calendar_off
    after insert or update on consent_settings
    for each row execute function calendar_consent_off();

-- ---------------------------------------------------------------------------
-- Guide and briefs
-- ---------------------------------------------------------------------------
create table guide_messages (
    id            bigint generated always as identity primary key,
    user_id       uuid not null references auth.users (id) on delete cascade,
    role          text not null check (role in ('user', 'assistant')),
    content       text not null check (length(content) <= 20000),
    created_at    timestamptz not null default now()
);
create index on guide_messages (user_id, created_at);

create table briefs (
    id            uuid primary key default gen_random_uuid(),
    user_id       uuid not null references auth.users (id) on delete cascade,
    brief_date    date not null,
    kind          text not null check (kind in ('morning', 'evening')),
    content       text not null,
    data          jsonb not null default '{}'::jsonb,
    created_at    timestamptz not null default now(),
    unique (user_id, brief_date, kind)
);

-- The user's time zone and when the briefs arrive (the hourly brief job reads these).
create table user_settings (
    user_id        uuid primary key references auth.users (id) on delete cascade,
    timezone       text not null default 'UTC' check (length(timezone) between 1 and 64),
    morning_brief  time not null default '07:00',
    evening_brief  time not null default '21:00',
    briefs_on      boolean not null default true,
    updated_at     timestamptz not null default now()
);

-- ---------------------------------------------------------------------------
-- RLS
-- ---------------------------------------------------------------------------
do $$
declare t text;
begin
  foreach t in array array['documents', 'timetable_entries', 'connector_accounts',
                           'calendar_events', 'guide_messages', 'briefs', 'user_settings'] loop
    execute format('alter table %I enable row level security;', t);
    execute format($p$create policy %1$s_owner on %1$I for all to authenticated
                       using (user_id = (select auth.uid()))
                       with check (user_id = (select auth.uid()));$p$, t);
    execute format('revoke truncate on %I from anon, authenticated;', t);
  end loop;
end $$;

-- Linking and unlinking happen in Edge Functions; a client may only read and remove the link.
revoke insert, update on connector_accounts from anon, authenticated;

alter table connector_tokens enable row level security;
revoke all on connector_tokens from anon, authenticated;

-- Guide replies are written by the guide function; a client writes only its own turns.
create policy guide_messages_user_only on guide_messages as restrictive for insert to authenticated
    with check (role = 'user');

-- Briefs are written by the brief function.
revoke insert, update on briefs from anon, authenticated;

-- ---------------------------------------------------------------------------
-- Storage: documents live under a folder named by the owner's id.
-- ---------------------------------------------------------------------------
insert into storage.buckets (id, name, public, file_size_limit)
values ('documents', 'documents', false, 20971520)
on conflict (id) do nothing;

create policy documents_owner_read on storage.objects for select to authenticated
    using (bucket_id = 'documents' and (storage.foldername(name))[1] = (select auth.uid())::text);
create policy documents_owner_write on storage.objects for insert to authenticated
    with check (bucket_id = 'documents' and (storage.foldername(name))[1] = (select auth.uid())::text);
create policy documents_owner_delete on storage.objects for delete to authenticated
    using (bucket_id = 'documents' and (storage.foldername(name))[1] = (select auth.uid())::text);

-- The web dashboard follows triggers and the log live.
alter publication supabase_realtime add table action_log;
