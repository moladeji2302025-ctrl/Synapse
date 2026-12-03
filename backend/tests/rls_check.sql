-- RLS and consent test for migrations 0001 to 0009.
--
-- Run on a Supabase project after all migrations are applied, as the `postgres` role:
-- paste into the SQL editor, or `psql "$DATABASE_URL" -f backend/tests/rls_check.sql`.
-- Everything happens inside one transaction that ends in ROLLBACK, so it leaves no users,
-- rows or helper functions behind. Each check prints "PASS ..."; the first failure stops the
-- run with "FAIL ..." and the reason. A clean run ends with "ALL RLS CHECKS PASSED".
--
-- Two test users, A and B, act through the `authenticated` role exactly as the apps will
-- (auth.uid() comes from request.jwt.claims). Nothing here uses the service role.

begin;

-- ---------------------------------------------------------------------------
-- Helpers (rolled back with the rest).
-- ---------------------------------------------------------------------------
create schema rls_test;

create function rls_test.expect_ok(label text, stmt text) returns void
language plpgsql as $f$
begin
    execute stmt;
    raise notice 'PASS  %', label;
end $f$;

create function rls_test.expect_error(label text, stmt text, allowed text[]) returns void
language plpgsql as $f$
begin
    begin
        execute stmt;
    exception when others then
        if sqlstate = any (allowed) then
            raise notice 'PASS  %  (refused: %)', label, sqlstate;
            return;
        end if;
        raise exception 'FAIL  %: got SQLSTATE % (%), expected one of %',
            label, sqlstate, sqlerrm, allowed;
    end;
    raise exception 'FAIL  %: the statement succeeded but should have been refused', label;
end $f$;

-- Runs a statement and checks how many rows it returned or touched.
create function rls_test.expect_rows(label text, stmt text, expected bigint) returns void
language plpgsql as $f$
declare n bigint;
begin
    execute stmt;
    get diagnostics n = row_count;
    if n <> expected then
        raise exception 'FAIL  %: % row(s), expected %', label, n, expected;
    end if;
    raise notice 'PASS  %', label;
end $f$;

-- For roles that must see nothing: zero rows, or no permission at all.
create function rls_test.expect_hidden(label text, stmt text) returns void
language plpgsql as $f$
declare n bigint;
begin
    begin
        execute stmt;
        get diagnostics n = row_count;
    exception when insufficient_privilege then
        raise notice 'PASS  %  (no permission)', label;
        return;
    end;
    if n <> 0 then
        raise exception 'FAIL  %: % row(s) visible, expected none', label, n;
    end if;
    raise notice 'PASS  %  (0 rows)', label;
end $f$;

grant usage on schema rls_test to authenticated, anon;
grant execute on all functions in schema rls_test to authenticated, anon;

-- Test users. Fixed ids so the checks below can name them.
insert into auth.users (id, email, aud, role)
values ('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'rls-a@example.invalid', 'authenticated', 'authenticated'),
       ('bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'rls-b@example.invalid', 'authenticated', 'authenticated');

do $test$
declare
    ua  constant uuid := 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
    ub  constant uuid := 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
    da  constant uuid := 'a0000000-0000-0000-0000-000000000001';
    da2 constant uuid := 'a0000000-0000-0000-0000-000000000002';
    db  constant uuid := 'b0000000-0000-0000-0000-000000000001';
    ea1 bigint; ea2 bigint; eb1 bigint;
    ra  bigint; rb  bigint;
    ev  bigint;
    n   bigint;
    bad text;
begin
    -- =======================================================================
    -- B sets up their own data, through the authenticated role.
    -- =======================================================================
    reset role;
    perform set_config('request.jwt.claims',
        json_build_object('sub', ub, 'role', 'authenticated')::text, true);
    set local role authenticated;

    insert into devices (id, user_id, platform, name) values (db, ub, 'android', 'B phone');
    insert into consent_settings (user_id, category, enabled) values (ub, 'app_use', true);
    insert into entities (user_id, kind, label) values (ub, 'app', 'B app') returning id into eb1;
    insert into rhythms (user_id, pattern_type, descriptor)
        values (ub, 'periodic', '{"weekday":1,"hour":9}') returning id into rb;
    insert into events (user_id, device_id, category, ts, type, app)
        values (ub, db, 'app_use', now(), 'app_use', 'B app');
    insert into plans (user_id, plan_date) values (ub, current_date);
    reset role;   -- embeddings are written server-side only since 0007
    insert into embeddings (user_id, source, content) values (ub, 'note', 'B note');
    set local role authenticated;
    insert into consent_settings (user_id, category, enabled) values (ub, 'location', true);
    insert into places (id, user_id, label, lat, lon, radius_m)
        values ('b1000000-0000-0000-0000-000000000001', ub, 'B library', 6.67, 3.15, 60);
    insert into task_rules (id, user_id, action, source, level, max_level)
        values ('b2000000-0000-0000-0000-000000000001', ub, 'dnd_on', 'learned', 'suggest', 'always');
    insert into routines (id, user_id, activity, weekday, hour, support, confidence, count, median_minute)
        values (gen_random_uuid(), ub, 'app:b', 1, 9, 1, 1, 4, 10);
    insert into action_log (id, user_id, rule_id, action, outcome, at)
        values (gen_random_uuid(), ub, 'b2000000-0000-0000-0000-000000000001', 'dnd_on', 'suggested', now());
    insert into task_rules (id, user_id, action, source, level, max_level)
        values ('b2000000-0000-0000-0000-000000000002', ub, 'dnd_off', 'learned', 'suggest', 'always');
    insert into rule_dependencies (user_id, rule_id, needs_rule_id)
        values (ub, 'b2000000-0000-0000-0000-000000000002', 'b2000000-0000-0000-0000-000000000001');
    insert into device_triggers (user_id, source_device_id, target_device_id, action)
        values (ub, db, db, 'pc_mute');
    insert into documents (user_id, name, storage_path) values (ub, 'b.pdf', ub::text || '/d/b.pdf');
    insert into timetable_entries (user_id, title, weekday, start_time, end_time) values (ub, 'B class', 1, '09:00', '10:00');
    insert into guide_messages (user_id, role, content) values (ub, 'user', 'B question');
    insert into user_settings (user_id, timezone) values (ub, 'Africa/Lagos');
    insert into consent_settings (user_id, category, enabled) values (ub, 'calendar', true);
    insert into calendar_events (user_id, external_id, title, starts_at, ends_at)
        values (ub, 'b-ev', 'B lecture', now(), now() + interval '1 hour');
    insert into export_jobs (user_id, client) values (ub, 'web');
    insert into profiles (user_id, first_name, needs) values (ub, 'B', array['planning']);
    update task_rules set level = 'ask_first' where id = 'b2000000-0000-0000-0000-000000000001';   -- writes level history
    raise notice 'PASS  B can create rows in every table';

    -- =======================================================================
    -- A acts from here on.
    -- =======================================================================
    reset role;
    perform set_config('request.jwt.claims',
        json_build_object('sub', ua, 'role', 'authenticated')::text, true);
    set local role authenticated;

    -- Own rows work ------------------------------------------------------------
    insert into devices (id, user_id, platform, name)
        values (da, ua, 'android', 'A phone'), (da2, ua, 'android', 'A old phone');
    insert into entities (user_id, kind, label) values (ua, 'app', 'A app 1') returning id into ea1;
    insert into entities (user_id, kind, label) values (ua, 'app', 'A app 2') returning id into ea2;
    insert into edges (user_id, src, dst, relation) values (ua, ea1, ea2, 'follows');
    insert into rhythms (user_id, pattern_type, descriptor)
        values (ua, 'periodic', '{"weekday":2,"hour":10}') returning id into ra;
    insert into suggestions (user_id, rhythm_id) values (ua, ra);
    insert into plans (user_id, plan_date) values (ua, current_date);
    reset role;
    insert into embeddings (user_id, source, content) values (ua, 'note', 'A note');
    set local role authenticated;
    raise notice 'PASS  A can create rows in every table (except events, before consent)';

    -- 1. Reading: A sees only A's rows ----------------------------------------
    foreach bad in array array['devices','consent_settings','consent_audit','events',
                               'entities','edges','rhythms','suggestions','plans','embeddings','places','routines','task_rules','action_log','device_triggers','rule_dependencies',
                               'documents','timetable_entries','connector_accounts','calendar_events','guide_messages','briefs','user_settings',
                               'rule_level_history','export_jobs','profiles']
    loop
        perform rls_test.expect_rows(
            format('A cannot read B''s %s', bad),
            format('select 1 from %I where user_id = %L', bad, ub), 0);
        perform rls_test.expect_rows(
            format('A reads %s without a filter and still sees no B rows', bad),
            format('select 1 from %I where user_id <> %L', bad, ua), 0);
    end loop;

    -- 2. Writing as someone else ----------------------------------------------
    perform rls_test.expect_error('A cannot insert a device owned by B',
        format('insert into devices (user_id, platform) values (%L, %L)', ub, 'android'),
        array['42501']);
    -- The consent check runs under A's RLS, so it cannot see B's consent and refuses first
    -- (23514); either refusal is correct, and A learns nothing about B's settings.
    perform rls_test.expect_error('A cannot insert an event owned by B (B has consented)',
        format('insert into events (user_id, category, ts, type) values (%L, %L, now(), %L)',
               ub, 'app_use', 'app_use'),
        array['42501', '23514']);
    perform rls_test.expect_error('A cannot set consent for B',
        format('insert into consent_settings (user_id, category, enabled) values (%L, %L, true)',
               ub, 'location'),
        array['42501']);
    perform rls_test.expect_rows('A cannot update B''s device',
        format('update devices set name = %L where id = %L', 'taken', db), 0);
    perform rls_test.expect_rows('A cannot delete B''s device',
        format('delete from devices where id = %L', db), 0);
    perform rls_test.expect_rows('A cannot delete B''s events',
        format('delete from events where user_id = %L', ub), 0);
    perform rls_test.expect_error('A cannot truncate a table (TRUNCATE ignores RLS)',
        'truncate events', array['42501']);
    perform rls_test.expect_error('A cannot hand one of A''s rows over to B',
        format('update devices set user_id = %L where id = %L', ub, da),
        array['42501', '23503']);

    -- 3. Owner-scoped foreign keys: no pointing at B's rows ----------------------
    insert into consent_settings (user_id, category, enabled) values (ua, 'app_use', true);
    perform rls_test.expect_error('A''s event cannot reference B''s device',
        format('insert into events (user_id, device_id, category, ts, type) values (%L, %L, %L, now(), %L)',
               ua, db, 'app_use', 'app_use'),
        array['23503']);
    perform rls_test.expect_error('A''s edge cannot reference B''s entity',
        format('insert into edges (user_id, src, dst, relation) values (%L, %s, %s, %L)',
               ua, ea1, eb1, 'co_occurs'),
        array['23503']);
    perform rls_test.expect_error('A''s suggestion cannot reference B''s rhythm',
        format('insert into suggestions (user_id, rhythm_id) values (%L, %s)', ua, rb),
        array['23503']);

    -- 4. Consent gate on events --------------------------------------------------
    perform rls_test.expect_ok('A can record an event under an enabled category',
        format('insert into events (user_id, device_id, category, ts, type, app) values (%L, %L, %L, now(), %L, %L)',
               ua, da, 'app_use', 'app_use', 'A app 1'));
    perform rls_test.expect_error('A cannot record under a category never enabled',
        format('insert into events (user_id, category, ts, type) values (%L, %L, now(), %L)',
               ua, 'location', 'place'),
        array['23514']);

    update consent_settings set enabled = false where user_id = ua and category = 'app_use';
    perform rls_test.expect_error('A cannot record once the category is switched off',
        format('insert into events (user_id, category, ts, type) values (%L, %L, now(), %L)',
               ua, 'app_use', 'app_use'),
        array['23514']);
    update consent_settings set enabled = true where user_id = ua and category = 'app_use';

    -- Retried uploads: the same client_event_id inserts once.
    perform rls_test.expect_rows('a retried upload inserts the event only once',
        format($s$insert into events (user_id, client_event_id, category, ts, type)
                  values (%L, %L, 'app_use', now(), 'app_use'), (%L, %L, 'app_use', now(), 'app_use')
                  on conflict (user_id, client_event_id) do nothing$s$,
               ua, 'c0000000-0000-0000-0000-000000000001', ua, 'c0000000-0000-0000-0000-000000000001'),
        1);

    -- Places need location consent, and cannot be written for someone else.
    perform rls_test.expect_error('A cannot save a place without location consent',
        format('insert into places (id, user_id, lat, lon, radius_m) values (gen_random_uuid(), %L, 6.6, 3.1, 50)', ua),
        array['23514']);
    insert into consent_settings (user_id, category, enabled) values (ua, 'location', true);
    perform rls_test.expect_ok('A can save a place with location consent',
        format('insert into places (id, user_id, label, lat, lon, radius_m) values (gen_random_uuid(), %L, %L, 6.6, 3.1, 50)', ua, 'A hall'));
    perform rls_test.expect_error('A cannot save a place owned by B',
        format('insert into places (id, user_id, lat, lon, radius_m) values (gen_random_uuid(), %L, 6.6, 3.1, 50)', ub),
        array['42501', '23514']);
    perform rls_test.expect_rows('A cannot rename B''s place',
        format('update places set label = %L where user_id = %L', 'taken', ub), 0);

    -- A's action log cannot point at B's rule.
    perform rls_test.expect_error('A''s action log cannot reference B''s rule',
        format('insert into action_log (id, user_id, rule_id, action, outcome, at) values (gen_random_uuid(), %L, %L, %L, %L, now())',
               ua, 'b2000000-0000-0000-0000-000000000001', 'dnd_on', 'executed'),
        array['23503']);

    -- Cross-device triggers go only to the user's own devices; dependencies stay acyclic.
    perform rls_test.expect_error('A cannot send a trigger to B''s device',
        format('insert into device_triggers (user_id, source_device_id, target_device_id, action) values (%L, %L, %L, %L)',
               ua, da, db, 'pc_mute'),
        array['23503']);
    perform rls_test.expect_error('a trigger cannot carry a command',
        format('insert into device_triggers (user_id, target_device_id, action, params) values (%L, %L, %L, %L)',
               ua, da, 'pc_launch', '{"command":"x"}'),
        array['23514']);
    perform rls_test.expect_error('a trigger action must be on the list',
        format('insert into device_triggers (user_id, target_device_id, action) values (%L, %L, %L)',
               ua, da, 'pay'),
        array['23514']);
    perform rls_test.expect_ok('A can trigger their own device',
        format('insert into device_triggers (user_id, source_device_id, target_device_id, action) values (%L, %L, %L, %L)',
               ua, da, da, 'pc_lock'));
    perform rls_test.expect_ok('A can save two rules',
        format($q$insert into task_rules (id, user_id, action, source, level, max_level) values
                  ('a2000000-0000-0000-0000-000000000001', %1$L, 'dnd_on', 'learned', 'suggest', 'always'),
                  ('a2000000-0000-0000-0000-000000000002', %1$L, 'dnd_off', 'learned', 'suggest', 'always')$q$, ua));
    perform rls_test.expect_ok('A can make one rule depend on another (link)',
        format($q$insert into rule_dependencies (user_id, rule_id, needs_rule_id) values
                  (%1$L, 'a2000000-0000-0000-0000-000000000002', 'a2000000-0000-0000-0000-000000000001')$q$, ua));
    perform rls_test.expect_error('a dependency cannot close a cycle',
        format('insert into rule_dependencies (user_id, rule_id, needs_rule_id) values (%L, %L, %L)',
               ua, 'a2000000-0000-0000-0000-000000000001', 'a2000000-0000-0000-0000-000000000002'),
        array['23514']);
    perform rls_test.expect_error('A cannot depend on B''s rule',
        format('insert into rule_dependencies (user_id, rule_id, needs_rule_id) values (%L, %L, %L)',
               ua, 'a2000000-0000-0000-0000-000000000001', 'b2000000-0000-0000-0000-000000000001'),
        array['23503']);

    -- 5. Category and type lists, payload guards ---------------------------------
    perform rls_test.expect_error('typing is not a consent category',
        format('insert into consent_settings (user_id, category, enabled) values (%L, %L, true)',
               ua, 'typing'),
        array['23514']);
    perform rls_test.expect_error('screen_content is not a consent category',
        format('insert into consent_settings (user_id, category, enabled) values (%L, %L, true)',
               ua, 'screen_content'),
        array['23514']);
    perform rls_test.expect_ok('connector_<name> categories are accepted',
        format('insert into consent_settings (user_id, category, enabled) values (%L, %L, false)',
               ua, 'connector_google_calendar'));
    perform rls_test.expect_error('event type input is refused',
        format('insert into events (user_id, category, ts, type) values (%L, %L, now(), %L)',
               ua, 'app_use', 'input'),
        array['23514']);
    perform rls_test.expect_error('a payload carrying a password is refused',
        format('insert into events (user_id, category, ts, type, payload) values (%L, %L, now(), %L, %L)',
               ua, 'app_use', 'app_use', '{"password":"x"}'),
        array['23514']);
    perform rls_test.expect_error('a payload carrying clipboard content is refused',
        format('insert into events (user_id, category, ts, type, payload) values (%L, %L, now(), %L, %L)',
               ua, 'app_use', 'app_use', '{"clipboard":"x"}'),
        array['23514']);
    perform rls_test.expect_error('notification text is refused without its own opt-in',
        format('insert into events (user_id, category, ts, type, payload) values (%L, %L, now(), %L, %L)',
               ua, 'app_use', 'notification', '{"text":"hello"}'),
        array['23514']);
    insert into consent_settings (user_id, category, enabled) values (ua, 'notifications_text', true);
    perform rls_test.expect_ok('notification text is accepted under notifications_text',
        format('insert into events (user_id, category, ts, type, payload) values (%L, %L, now(), %L, %L)',
               ua, 'notifications_text', 'notification', '{"text":"hello"}'));

    -- 6. consent_audit: trigger-written, readable, never writable ----------------
    -- A's changes so far: app_use on, off, on; location on; connector off; notifications_text on = 6.
    select count(*) into n from consent_audit where user_id = ua;
    if n <> 6 then
        raise exception 'FAIL  consent_audit holds % rows for A, expected 6', n;
    end if;
    raise notice 'PASS  every consent change wrote one audit row';

    update consent_settings set enabled = true where user_id = ua and category = 'app_use';
    select count(*) into n from consent_audit where user_id = ua;
    if n <> 6 then
        raise exception 'FAIL  an update that changed nothing wrote an audit row';
    end if;
    raise notice 'PASS  an update that changes nothing writes no audit row';

    -- supabase-js saves settings with an upsert; an existing row must not log a phantom insert.
    insert into consent_settings (user_id, category, enabled) values (ua, 'app_use', true)
        on conflict (user_id, category) do update set enabled = excluded.enabled;
    select count(*) into n from consent_audit where user_id = ua;
    if n <> 6 then
        raise exception 'FAIL  an upsert of an unchanged setting wrote % audit row(s)', n - 6;
    end if;
    raise notice 'PASS  an upsert of an unchanged setting writes no audit row';

    insert into consent_settings (user_id, category, enabled) values (ua, 'app_use', false)
        on conflict (user_id, category) do update set enabled = excluded.enabled;
    select count(*) into n from consent_audit where user_id = ua;
    if n <> 7 then
        raise exception 'FAIL  an upsert that switched a setting off wrote % audit row(s), expected 1', n - 6;
    end if;
    raise notice 'PASS  an upsert that changes a setting writes exactly one audit row';
    update consent_settings set enabled = true where user_id = ua and category = 'app_use';

    perform rls_test.expect_error('A cannot insert into consent_audit',
        format('insert into consent_audit (user_id, category, enabled) values (%L, %L, true)',
               ua, 'location'),
        array['42501']);
    perform rls_test.expect_error('A cannot edit consent_audit',
        'update consent_audit set enabled = not enabled', array['42501']);
    perform rls_test.expect_error('A cannot erase consent_audit',
        'delete from consent_audit', array['42501']);

    -- 7. Deleting a device clears only device_id ---------------------------------
    insert into events (user_id, device_id, category, ts, type)
        values (ua, da2, 'app_use', now(), 'app_use') returning id into ev;
    delete from devices where id = da2;
    perform rls_test.expect_rows('deleting a device keeps its events, owned by the same user',
        format('select 1 from events where id = %s and device_id is null and user_id = %L', ev, ua), 1);

    -- 8. B still sees none of A's rows ------------------------------------------
    reset role;
    perform set_config('request.jwt.claims',
        json_build_object('sub', ub, 'role', 'authenticated')::text, true);
    set local role authenticated;
    perform rls_test.expect_rows('B cannot read A''s consent history',
        format('select 1 from consent_audit where user_id = %L', ua), 0);
    perform rls_test.expect_rows('B cannot read A''s events',
        format('select 1 from events where user_id = %L', ua), 0);

    -- 9. Signed-out visitors see nothing -----------------------------------------
    reset role;
    perform set_config('request.jwt.claims', '', true);
    set local role anon;
    foreach bad in array array['devices','consent_settings','consent_audit','events',
                               'entities','edges','rhythms','suggestions','plans','embeddings','places','routines','task_rules','action_log','device_triggers','rule_dependencies',
                               'documents','timetable_entries','connector_accounts','calendar_events','guide_messages','briefs','user_settings',
                               'rule_level_history','export_jobs','profiles']
    loop
        perform rls_test.expect_hidden(format('anon sees nothing in %s', bad),
                                       format('select 1 from %I', bad));
    end loop;
    perform rls_test.expect_error('anon cannot insert events',
        format('insert into events (user_id, category, ts, type) values (%L, %L, now(), %L)',
               ua, 'app_use', 'app_use'),
        array['42501', '23514']);

    -- 10. No admin bypass anywhere -----------------------------------------------
    reset role;
    select string_agg(c.relname, ', ') into bad
    from pg_class c join pg_namespace s on s.oid = c.relnamespace
    where s.nspname = 'public' and c.relkind = 'r' and not c.relrowsecurity;
    if bad is not null then
        raise exception 'FAIL  row-level security is off on: %', bad;
    end if;
    raise notice 'PASS  row-level security is on for every public table';

    select string_agg(tablename || '.' || policyname, ', ') into bad
    from pg_policies
    where schemaname = 'public'
      and permissive = 'PERMISSIVE'
      and (roles::text <> '{authenticated}'
           or coalesce(qual, '') not ilike '%user_id = ( SELECT auth.uid()%'
           or (with_check is not null and with_check not ilike '%user_id = ( SELECT auth.uid()%'));
    if bad is not null then
        raise exception 'FAIL  policies that are not owner-only for authenticated: %', bad;
    end if;
    raise notice 'PASS  every policy is owner-only, for authenticated, using (select auth.uid())';

    select count(*) into n from pg_policies
    where schemaname = 'public' and tablename = 'consent_audit' and cmd <> 'SELECT';
    if n <> 0 then
        raise exception 'FAIL  consent_audit has a policy for writing';
    end if;
    raise notice 'PASS  consent_audit has a read policy only';

    -- 11. Full product tables (0006) ---------------------------------------------
    perform set_config('request.jwt.claims',
        json_build_object('sub', ua, 'role', 'authenticated')::text, true);
    set local role authenticated;

    perform rls_test.expect_error('a client cannot link a connector account itself',
        format('insert into connector_accounts (user_id, provider) values (%L, %L)', ua, 'google_calendar'), array['42501']);
    perform rls_test.expect_hidden('connector tokens are unreadable by clients', 'select * from connector_tokens');
    perform rls_test.expect_error('a client cannot write the guide''s replies',
        format('insert into guide_messages (user_id, role, content) values (%L, %L, %L)', ua, 'assistant', 'fake'), array['42501']);
    perform rls_test.expect_ok('a client can write its own guide question',
        format('insert into guide_messages (user_id, role, content) values (%L, %L, %L)', ua, 'user', 'hello'));
    perform rls_test.expect_error('a client cannot write briefs',
        format('insert into briefs (user_id, brief_date, kind, content) values (%L, current_date, %L, %L)', ua, 'morning', 'x'), array['42501']);
    perform rls_test.expect_error('a document must live under its owner''s folder',
        format('insert into documents (user_id, name, storage_path) values (%L, %L, %L)', ua, 'x.pdf', ub::text || '/x.pdf'), array['23514']);
    perform rls_test.expect_error('a class must end after it starts',
        format('insert into timetable_entries (user_id, title, weekday, start_time, end_time) values (%L, %L, 1, %L, %L)', ua, 'x', '10:00', '09:00'), array['23514']);

    perform rls_test.expect_error('calendar events need calendar consent',
        format('insert into calendar_events (user_id, external_id, starts_at, ends_at) values (%L, %L, now(), now())', ua, 'a-ev'), array['23514']);
    insert into consent_settings (user_id, category, enabled) values (ua, 'calendar', true);
    perform rls_test.expect_ok('with consent a calendar event is stored',
        format('insert into calendar_events (user_id, external_id, starts_at, ends_at) values (%L, %L, now(), now())', ua, 'a-ev'));
    update consent_settings set enabled = false where user_id = ua and category = 'calendar';
    perform rls_test.expect_rows('turning calendar consent off removes the events',
        format('select 1 from calendar_events where user_id = %L', ua), 0);

    perform rls_test.expect_error('a link task must be http(s)',
        format('insert into task_rules (id, user_id, action, source, level, max_level, params) values (gen_random_uuid(), %L, %L, %L, %L, %L, %L)',
            ua, 'pc_open_url', 'user', 'suggest', 'ask_first', '{"url":"file:///C:/x"}'), array['23514']);
    perform rls_test.expect_error('task parameters can never carry a password',
        format('insert into task_rules (id, user_id, action, source, level, max_level, params) values (gen_random_uuid(), %L, %L, %L, %L, %L, %L)',
            ua, 'pc_launch', 'user', 'suggest', 'ask_first', '{"app":"x","password":"y"}'), array['23514']);
    perform rls_test.expect_error('an unknown action is refused',
        format('insert into task_rules (id, user_id, action, source, level, max_level) values (gen_random_uuid(), %L, %L, %L, %L, %L)',
            ua, 'pay_bill', 'user', 'suggest', 'ask_first'), array['23514']);
    perform rls_test.expect_error('a message task needs a recipient and text',
        format('insert into task_rules (id, user_id, action, source, level, max_level, params) values (gen_random_uuid(), %L, %L, %L, %L, %L, %L)',
            ua, 'whatsapp_send', 'user', 'suggest', 'ask_first', '{"to":"2348000000000"}'), array['23514']);
    perform rls_test.expect_ok('a message task with a recipient and text is stored',
        format('insert into task_rules (id, user_id, action, source, level, max_level, params) values (gen_random_uuid(), %L, %L, %L, %L, %L, %L)',
            ua, 'whatsapp_send', 'user', 'suggest', 'ask_first', '{"to":"2348000000000","text":"On my way"}'));

    insert into consent_settings (user_id, category, enabled) values (ua, 'pc_files', true);
    perform rls_test.expect_ok('the folder outline is an allowed event type',
        format('insert into events (user_id, category, ts, type, payload) values (%L, %L, now(), %L, %L)',
            ua, 'pc_files', 'folders', '{"documents":[]}'));

    reset role;
    select count(*) into n from pg_policies
    where schemaname = 'public' and tablename = 'guide_messages' and policyname = 'guide_messages_user_only'
      and permissive = 'RESTRICTIVE';
    if n <> 1 then
        raise exception 'FAIL  guide_messages is missing its restrictive user-only insert policy';
    end if;
    raise notice 'PASS  guide_messages carries a restrictive user-only insert policy';

    -- 11b. Remaining pieces (0007) ----------------------------------------------
    perform set_config('request.jwt.claims',
        json_build_object('sub', ua, 'role', 'authenticated')::text, true);
    set local role authenticated;

    perform rls_test.expect_ok('the phone can store a replanned day',
        format('update plans set replanned_items = %L, replanned_at = now() where user_id = %L and plan_date = current_date',
            '[{"label":"Library","state":"moved"}]', ua));
    perform rls_test.expect_error('a replanned day must be a list',
        format('update plans set replanned_items = %L where user_id = %L', '{"x":1}', ua), array['23514']);

    insert into task_rules (id, user_id, action, source, level, max_level)
        values ('a2000000-0000-0000-0000-000000000009', ua, 'dnd_on', 'learned', 'suggest', 'always');
    update task_rules set level = 'ask_first' where id = 'a2000000-0000-0000-0000-000000000009';
    update task_rules set level = 'suggest', locked_until = now() + interval '7 days' where id = 'a2000000-0000-0000-0000-000000000009';
    update task_rules set observed = observed + 1 where id = 'a2000000-0000-0000-0000-000000000009';   -- no level change
    perform rls_test.expect_rows('each level change is recorded once, with its reason',
        format('select 1 from rule_level_history where rule_id = %L', 'a2000000-0000-0000-0000-000000000009'), 3);
    perform rls_test.expect_rows('a rise is recorded as earned',
        format('select 1 from rule_level_history where rule_id = %L and reason = %L', 'a2000000-0000-0000-0000-000000000009', 'threshold'), 1);
    perform rls_test.expect_rows('a drop with a lock is recorded as a cancel',
        format('select 1 from rule_level_history where rule_id = %L and reason = %L', 'a2000000-0000-0000-0000-000000000009', 'cancel'), 1);
    perform rls_test.expect_error('a client cannot write level history',
        format('insert into rule_level_history (user_id, rule_id, to_level, reason) values (%L, %L, %L, %L)',
            ua, 'a2000000-0000-0000-0000-000000000009', 'always', 'user'), array['42501']);
    perform rls_test.expect_error('a client cannot rewrite level history',
        'update rule_level_history set reason = ''user''', array['42501']);

    perform rls_test.expect_error('a client cannot write embeddings',
        format('insert into embeddings (user_id, source, content) values (%L, %L, %L)', ua, 'note', 'x'), array['42501']);
    perform rls_test.expect_ok('a client can record its own export',
        format('insert into export_jobs (user_id, client) values (%L, %L)', ua, 'web'));
    perform rls_test.expect_error('a client cannot record an export for someone else',
        format('insert into export_jobs (user_id, client) values (%L, %L)', ub, 'web'), array['42501']);

    reset role;
    -- Connector data: unlinking removes it; turning the category off removes it.
    insert into connector_accounts (id, user_id, provider, account_label)
        values ('a3000000-0000-0000-0000-000000000001', ua, 'json_api', 'api.example.com');
    insert into consent_settings (user_id, category, enabled) values (ua, 'connector_json_api', true);
    insert into events (user_id, category, ts, type, title, connector_account_id)
        values (ua, 'connector_json_api', now(), 'connector', 'Standup', 'a3000000-0000-0000-0000-000000000001');
    delete from connector_accounts where id = 'a3000000-0000-0000-0000-000000000001';
    select count(*) into n from events where user_id = ua and category = 'connector_json_api';
    if n <> 0 then raise exception 'FAIL  unlinking a connector left % event(s)', n; end if;
    raise notice 'PASS  unlinking a connector removes what it brought';

    insert into events (user_id, category, ts, type, title) values (ua, 'connector_json_api', now(), 'connector', 'Gym');
    update consent_settings set enabled = false where user_id = ua and category = 'connector_json_api';
    select count(*) into n from events where user_id = ua and category = 'connector_json_api';
    if n <> 0 then raise exception 'FAIL  turning a connector category off left % event(s)', n; end if;
    raise notice 'PASS  turning a connector category off removes its events';

    perform rls_test.expect_error('connector config never holds a secret',
        format('insert into connector_accounts (user_id, provider, config) values (%L, %L, %L)', ua, 'mcp', '{"token":"x"}'), array['23514']);
    perform rls_test.expect_error('a second Google account is refused',
        format('insert into connector_accounts (user_id, provider) values (%L, %L), (%L, %L)', ua, 'google_calendar', ua, 'google_calendar'), array['23505']);
    perform rls_test.expect_ok('several calendar feeds are allowed',
        format('insert into connector_accounts (user_id, provider) values (%L, %L), (%L, %L)', ua, 'ics_feed', ua, 'ics_feed'));
    perform rls_test.expect_error('connector addresses must be https',
        format('insert into connector_tokens (account_id, user_id, endpoint) select id, %L, %L from connector_accounts where user_id = %L and provider = %L limit 1',
            ua, 'http://example.com/feed.ics', ua, 'ics_feed'), array['23514']);

    -- 11c. Onboarding (0008) ----------------------------------------------------
    perform set_config('request.jwt.claims',
        json_build_object('sub', ua, 'role', 'authenticated')::text, true);
    set local role authenticated;
    perform rls_test.expect_ok('a user can save their own profile',
        format('insert into profiles (user_id, first_name, needs, devices) values (%L, %L, %L, %L)', ua, 'A', '{planning,focus}', '{android}'));
    perform rls_test.expect_error('a profile need must be one of the known ones',
        format('update profiles set needs = %L where user_id = %L', '{planning,hacking}', ua), array['23514']);
    perform rls_test.expect_error('a user cannot write someone else''s profile',
        format('insert into profiles (user_id, first_name) values (%L, %L)', ub, 'X'), array['42501', '23505']);
    reset role;

    -- 11d. Presence (0009) ------------------------------------------------------
    perform set_config('request.jwt.claims',
        json_build_object('sub', ua, 'role', 'authenticated')::text, true);
    set local role authenticated;
    perform device_heartbeat(da, 150);
    perform rls_test.expect_rows('a heartbeat puts the device online for its time',
        format('select 1 from devices where id = %L and online_until > now() + interval ''2 minutes'' and last_seen is not null', da), 1);
    perform device_heartbeat(da, 100000);
    perform rls_test.expect_rows('a heartbeat cannot keep a device online for more than 15 minutes',
        format('select 1 from devices where id = %L and online_until <= now() + interval ''15 minutes''', da), 1);
    perform device_offline(da);
    perform rls_test.expect_rows('going offline ends it at once',
        format('select 1 from devices where id = %L and online_until <= now()', da), 1);
    perform device_heartbeat(db, 150);
    reset role;
    select count(*) into n from devices where id = db and online_until is not null;
    if n <> 0 then raise exception 'FAIL  A''s heartbeat changed B''s device'; end if;
    raise notice 'PASS  a heartbeat cannot touch another user''s device';
    perform set_config('request.jwt.claims', '', true);
    set local role anon;
    perform rls_test.expect_error('signed-out visitors cannot send heartbeats',
        format('select device_heartbeat(%L, 150)', da), array['42501']);
    reset role;

    -- 12. Deleting the account removes everything --------------------------------
    delete from auth.users where id = ua;
    foreach bad in array array['devices','consent_settings','consent_audit','events',
                               'entities','edges','rhythms','suggestions','plans','embeddings','places','routines','task_rules','action_log','device_triggers','rule_dependencies',
                               'documents','timetable_entries','connector_accounts','calendar_events','guide_messages','briefs','user_settings',
                               'rule_level_history','export_jobs','profiles']
    loop
        execute format('select count(*) from %I where user_id = %L', bad, ua) into n;
        if n <> 0 then
            raise exception 'FAIL  % row(s) left in % after deleting the account', n, bad;
        end if;
    end loop;
    raise notice 'PASS  deleting an account deletes all of its rows';

    raise notice 'ALL RLS CHECKS PASSED';
end
$test$;

rollback;
