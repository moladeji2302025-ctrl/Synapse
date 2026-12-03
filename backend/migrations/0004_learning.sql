-- Synapse 0004: what the phone learns and does, for the student's records and the evaluation.
-- The learners and the rule engine run on the phone; these tables receive their results:
--   routines     learned routines and the student's verdict on each (routine precision/recall)
--   task_rules   learned and seeded tasks with their autonomy state (the earned-autonomy ladder)
--   action_log   every suggestion, prompt, announcement, action, cancel and undo (acceptance,
--                cancellation, undo, false-trigger and delay results)
-- plans gains the study fields: which study day it was and whether automation ran that day.
-- Ids are chosen on the phone and are stable across re-learning.

create table routines (
    id             uuid primary key,
    user_id        uuid not null references auth.users (id) on delete cascade,
    activity       text not null,                       -- app:<package> | place:<place id>
    weekday        smallint not null check (weekday between 1 and 7),   -- ISO, Monday = 1
    hour           smallint not null check (hour between 0 and 23),
    place_id       uuid,
    support        double precision not null,
    confidence     double precision not null,
    count          integer not null,
    median_minute  smallint not null check (median_minute between 0 and 59),
    median_duration_min integer not null default 60 check (median_duration_min > 0),
    active         boolean not null default true,       -- false once it stops passing the thresholds
    verdict        text check (verdict in ('confirmed', 'rejected')),
    updated_at     timestamptz not null default now(),
    unique (user_id, id)
);
create index on routines (user_id, weekday, hour);

create table task_rules (
    id             uuid primary key,
    user_id        uuid not null references auth.users (id) on delete cascade,
    action         text not null check (action in
                       ('dnd_on', 'dnd_off', 'ringer_silent', 'ringer_vibrate', 'ringer_normal')),
    place_id       uuid,                                -- null = any place
    bucket         smallint check (bucket between 0 and 23),           -- null = any time
    calendar_busy  boolean,                             -- null = either
    source         text not null check (source in ('learned', 'seeded')),
    support        double precision,
    confidence     double precision,
    count          integer,
    level          text not null check (level in ('suggest', 'ask_first', 'always')),
    max_level      text not null check (max_level in ('suggest', 'ask_first', 'always')),
    accepted       integer not null default 0,
    rejected       integer not null default 0,
    observed       integer not null default 0,
    locked_until   timestamptz,
    active         boolean not null default true,
    verdict        text check (verdict in ('confirmed', 'rejected')),
    updated_at     timestamptz not null default now(),
    unique (user_id, id)
);
create index on task_rules (user_id);

create table action_log (
    id                uuid primary key,
    user_id           uuid not null references auth.users (id) on delete cascade,
    rule_id           uuid,
    device_id         uuid,
    action            text not null,
    level             text check (level in ('suggest', 'ask_first', 'always')),
    outcome           text not null check (outcome in (
                          'suggested', 'asked', 'announced', 'accepted', 'rejected', 'cancelled',
                          'executed', 'undone', 'expired', 'failed', 'withheld', 'manual')),
    condition_met_at  timestamptz,
    at                timestamptz not null,
    place_id          uuid,
    study_day         integer,
    automation_on     boolean,
    unique (user_id, id)
);
create index on action_log (user_id, at);

-- Owner-scoped references, as in 0002: a log row can only name the user's own rule and device.
alter table action_log
    add constraint action_log_rule_fkey
        foreign key (user_id, rule_id) references task_rules (user_id, id) on delete set null (rule_id),
    add constraint action_log_device_fkey
        foreign key (user_id, device_id) references devices (user_id, id) on delete set null (device_id);

alter table plans
    add column study_day integer,
    add column automation_on boolean;

do $$
declare t text;
begin
  foreach t in array array['routines', 'task_rules', 'action_log'] loop
    execute format('alter table %I enable row level security;', t);
    execute format($p$create policy %1$s_owner on %1$I for all to authenticated
                       using (user_id = (select auth.uid()))
                       with check (user_id = (select auth.uid()));$p$, t);
    execute format('revoke truncate on %I from anon, authenticated;', t);
  end loop;
end $$;
