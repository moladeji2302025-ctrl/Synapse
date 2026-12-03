-- 0009: which of a user's devices are online, and when each was last seen.
--
--   devices + online_until   until when the device counts as online. Each running device checks
--                            in on a short interval (PC and web every minute, phone every two)
--                            with device_heartbeat(); a clean exit calls device_offline(). A
--                            device that stops checking in (killed, asleep, no network) drops
--                            offline by itself when online_until passes.
--   devices.last_seen        set on every check-in (and on going offline): "last seen at".
--
-- Times come from the database clock, never the device's, so a wrong clock on one device does
-- not make it look online forever. devices is published over Realtime so open screens update
-- at once; RLS keeps every user to their own devices.

alter table devices add column online_until timestamptz;

create function device_heartbeat(device uuid, ttl_seconds int default 150)
returns timestamptz
language sql volatile security invoker set search_path = public as $$
    update devices
       set last_seen = now(),
           online_until = now() + make_interval(secs => least(greatest(ttl_seconds, 30), 900))
     where id = device and user_id = (select auth.uid())
    returning online_until;
$$;

create function device_offline(device uuid)
returns void
language sql volatile security invoker set search_path = public as $$
    update devices set last_seen = now(), online_until = now()
     where id = device and user_id = (select auth.uid());
$$;

revoke all on function device_heartbeat(uuid, int) from public, anon;
revoke all on function device_offline(uuid) from public, anon;
grant execute on function device_heartbeat(uuid, int) to authenticated;
grant execute on function device_offline(uuid) to authenticated;

alter publication supabase_realtime add table devices;
