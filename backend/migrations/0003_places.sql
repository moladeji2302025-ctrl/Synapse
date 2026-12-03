-- Synapse 0003: named places.
-- Places are found on the phone by clustering its own location readings (DBSCAN, eps 50 m,
-- minPts 5); the raw readings never leave the phone. Only each place's centre, radius and the
-- label the user gave it are uploaded, and only while location consent is on.
-- Events refer to a place through payload.place_id and context.place_id.

create table places (
    id          uuid primary key,               -- chosen on the phone, stable across re-clustering
    user_id     uuid not null references auth.users (id) on delete cascade,
    label       text,                           -- set by the user; null until named
    lat         double precision not null check (lat between -90 and 90),
    lon         double precision not null check (lon between -180 and 180),
    radius_m    double precision not null check (radius_m > 0 and radius_m <= 500),
    created_at  timestamptz not null default now(),
    updated_at  timestamptz not null default now(),
    unique (user_id, id)
);
create index on places (user_id);

-- A place row exists only while location consent is on, like any location event.
create function enforce_place_consent() returns trigger
language plpgsql set search_path = public as $$
begin
    if not exists (
        select 1 from consent_settings
        where user_id = new.user_id and category = 'location' and enabled
    ) then
        raise exception 'consent for category location is not enabled'
            using errcode = 'check_violation';
    end if;
    new.updated_at := now();
    return new;
end $$;

create trigger places_consent_gate
    before insert or update on places
    for each row execute function enforce_place_consent();

alter table places enable row level security;
create policy places_owner on places for all to authenticated
    using (user_id = (select auth.uid()))
    with check (user_id = (select auth.uid()));

revoke truncate on places from anon, authenticated;
