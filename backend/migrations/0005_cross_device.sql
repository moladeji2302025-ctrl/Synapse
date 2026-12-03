-- Synapse 0005 (full product): cross-device triggers and task dependencies.
--
-- device_triggers  one device asks another of the same user to act ("arrived at the library"
--                  on the phone -> mute the PC). Delivered over Supabase Realtime, with polling
--                  as the fallback; the target records what it did. Actions come from a fixed
--                  list of official-API actions: never payments, never passwords, never an
--                  arbitrary command.
-- rule_dependencies  a task waits for its preconditions (topological order); if a precondition
--                  never happens within expires_after_s, the dependant expires and the user is told.

create table device_triggers (
    id                uuid primary key default gen_random_uuid(),
    user_id           uuid not null references auth.users (id) on delete cascade,
    source_device_id  uuid,
    target_device_id  uuid not null,
    rule_id           uuid,
    action            text not null check (action in (
                          -- phone
                          'dnd_on', 'dnd_off', 'ringer_silent', 'ringer_vibrate', 'ringer_normal',
                          -- PC
                          'pc_mute', 'pc_unmute', 'pc_volume', 'pc_wifi_on', 'pc_wifi_off',
                          'pc_bluetooth_on', 'pc_bluetooth_off', 'pc_launch', 'pc_lock')),
    params            jsonb not null default '{}'::jsonb,
    -- How the target behaves before acting: announce with a chance to cancel, or act at once
    -- (the task is set to always).
    level             text not null default 'ask_first' check (level in ('suggest', 'ask_first', 'always')),
    created_at        timestamptz not null default now(),
    expires_at        timestamptz not null default now() + interval '10 minutes',
    delivered_at      timestamptz,
    done_at           timestamptz,
    outcome           text check (outcome in ('executed', 'cancelled', 'rejected', 'failed', 'expired')),
    unique (user_id, id),
    check (expires_at > created_at),
    check (not (params ?| array['password','pin','passcode','cvv','card_number','command','script']))
);
create index on device_triggers (user_id, target_device_id, created_at) where done_at is null;

-- Both devices must be the same user's (owner-scoped, as in 0002).
alter table device_triggers
    add constraint device_triggers_source_fkey
        foreign key (user_id, source_device_id) references devices (user_id, id) on delete set null (source_device_id),
    add constraint device_triggers_target_fkey
        foreign key (user_id, target_device_id) references devices (user_id, id) on delete cascade,
    add constraint device_triggers_rule_fkey
        foreign key (user_id, rule_id) references task_rules (user_id, id) on delete set null (rule_id);

create table rule_dependencies (
    user_id          uuid not null references auth.users (id) on delete cascade,
    rule_id          uuid not null,
    needs_rule_id    uuid not null,
    expires_after_s  integer not null default 3600 check (expires_after_s > 0),
    primary key (user_id, rule_id, needs_rule_id),
    check (rule_id <> needs_rule_id),
    foreign key (user_id, rule_id) references task_rules (user_id, id) on delete cascade,
    foreign key (user_id, needs_rule_id) references task_rules (user_id, id) on delete cascade
);

-- A dependency may not close a cycle (the plan orders tasks topologically).
create function rule_dependencies_acyclic() returns trigger
language plpgsql set search_path = public as $$
begin
    if exists (
        with recursive reach(id) as (
            select new.needs_rule_id
            union
            select d.needs_rule_id from rule_dependencies d join reach r on d.rule_id = r.id
            where d.user_id = new.user_id
        )
        select 1 from reach where id = new.rule_id
    ) then
        raise exception 'dependency would create a cycle' using errcode = 'check_violation';
    end if;
    return new;
end $$;

create trigger rule_dependencies_no_cycle
    before insert or update on rule_dependencies
    for each row execute function rule_dependencies_acyclic();

do $$
declare t text;
begin
  foreach t in array array['device_triggers', 'rule_dependencies'] loop
    execute format('alter table %I enable row level security;', t);
    execute format($p$create policy %1$s_owner on %1$I for all to authenticated
                       using (user_id = (select auth.uid()))
                       with check (user_id = (select auth.uid()));$p$, t);
    execute format('revoke truncate on %I from anon, authenticated;', t);
  end loop;
end $$;

-- Realtime: targets subscribe to inserts on their own rows (RLS applies to Realtime too).
alter publication supabase_realtime add table device_triggers;
