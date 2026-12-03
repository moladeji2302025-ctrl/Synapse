-- 0008: what the user tells the system when they first sign in (the web onboarding).
--
--   profiles   one row per user: name, where and what they study, what they want help with,
--              when their day usually starts and ends, which devices they use, and when
--              onboarding was finished (null = show it). Read by the guide and the briefs.
--
-- Recording consent is not here: categories are switched on only on the device that records
-- (where the system permission is granted); onboarding never turns one on.

create table profiles (
    user_id        uuid primary key references auth.users (id) on delete cascade,
    first_name     text check (length(first_name) <= 80),
    last_name      text check (length(last_name) <= 80),
    university     text check (length(university) <= 120),
    course         text check (length(course) <= 120),
    year_of_study  text check (year_of_study in ('1', '2', '3', '4', '5', '6', 'postgrad', 'other')),
    needs          text[] not null default '{}'
                   check (needs <@ array['planning', 'timekeeping', 'remembering', 'starting', 'focus', 'other']),
    wake_time      time,
    sleep_time     time,
    devices        text[] not null default '{}' check (devices <@ array['android', 'pc', 'web']),
    onboarded_at   timestamptz,
    updated_at     timestamptz not null default now()
);

alter table profiles enable row level security;
create policy profiles_owner on profiles for all to authenticated
    using (user_id = (select auth.uid()))
    with check (user_id = (select auth.uid()));
revoke truncate on profiles from anon, authenticated;
