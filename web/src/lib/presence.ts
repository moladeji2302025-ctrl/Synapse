import { useEffect, useState } from 'react';
import { supabase } from './supabase';
import { demo } from './demo';
import type { Row } from './data';

/*
 * Presence (migration 0009). This browser is one of the user's devices: it registers itself
 * once (an id kept in localStorage per user), checks in every minute while the dashboard is
 * open (device_heartbeat, online for 150 s from the database's clock), and marks itself offline
 * when the tab closes. Every device's state is read from devices.online_until / last_seen.
 */

const BEAT_MS = 60_000;
const TTL_S = 150;

export function webDeviceId(userId: string): string {
  const key = `web-device:${userId}`;
  let id = localStorage.getItem(key);
  if (!id) { id = crypto.randomUUID(); localStorage.setItem(key, id); }
  return id;
}

function browserName(): string {
  const ua = navigator.userAgent;
  const browser = /Edg\//.test(ua) ? 'Edge' : /OPR\//.test(ua) ? 'Opera' : /Firefox\//.test(ua) ? 'Firefox' : /Chrome\//.test(ua) ? 'Chrome' : /Safari\//.test(ua) ? 'Safari' : 'Browser';
  const os = /Windows/.test(ua) ? 'Windows' : /Android/.test(ua) ? 'Android' : /iPhone|iPad/.test(ua) ? 'iOS' : /Mac OS X/.test(ua) ? 'macOS' : /Linux/.test(ua) ? 'Linux' : '';
  return os ? `${browser} on ${os}` : browser;
}

/** Registers this browser and keeps it online while the dashboard is open. */
export function useWebPresence(userId: string) {
  useEffect(() => {
    if (demo) return;
    const id = webDeviceId(userId);
    let stopped = false;
    const beat = () => { if (!stopped) supabase.rpc('device_heartbeat', { device: id, ttl_seconds: TTL_S }).then(() => {}); };
    supabase.from('devices').upsert({ id, user_id: userId, platform: 'web', name: browserName() }, { onConflict: 'id', ignoreDuplicates: true })
      .then(beat);
    const timer = setInterval(beat, BEAT_MS);
    const onVisible = () => { if (document.visibilityState === 'visible') beat(); };
    // Closing the tab: a keepalive request still goes out while the page unloads. It must be
    // sent synchronously, so the token is kept at hand rather than looked up then.
    let token: string | undefined;
    supabase.auth.getSession().then(({ data }) => { token = data.session?.access_token; });
    const { data: sub } = supabase.auth.onAuthStateChange((_e, s) => { token = s?.access_token; });
    const onHide = () => {
      const url = import.meta.env.VITE_SUPABASE_URL as string, key = import.meta.env.VITE_SUPABASE_ANON_KEY as string;
      if (!token || !url) return;
      fetch(`${url}/rest/v1/rpc/device_offline`, {
        method: 'POST', keepalive: true, body: JSON.stringify({ device: id }),
        headers: { apikey: key, authorization: `Bearer ${token}`, 'content-type': 'application/json' },
      }).catch(() => {});
    };
    document.addEventListener('visibilitychange', onVisible);
    addEventListener('pagehide', onHide);
    return () => {
      stopped = true;
      clearInterval(timer);
      sub.subscription.unsubscribe();
      document.removeEventListener('visibilitychange', onVisible);
      removeEventListener('pagehide', onHide);
    };
  }, [userId]);
}

/** Re-renders every [ms] so an online state flips to "last seen" when its time runs out. */
export function useNow(ms = 30_000): number {
  const [now, setNow] = useState(Date.now());
  useEffect(() => { const t = setInterval(() => setNow(Date.now()), ms); return () => clearInterval(t); }, [ms]);
  return now;
}

export const isOnline = (d: Row, now = Date.now()) => Boolean(d.online_until && Date.parse(d.online_until) > now);

/** "Online", "Last seen 14:02", "Last seen yesterday 21:10", "Last seen 3 Dec", or "Not seen yet". */
export function presenceLabel(d: Row, now = Date.now()): string {
  if (isOnline(d, now)) return 'Online';
  if (!d.last_seen) return 'Not seen yet';
  const seen = new Date(d.last_seen), today = new Date(now);
  const time = seen.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  const days = Math.round((new Date(today.toDateString()).getTime() - new Date(seen.toDateString()).getTime()) / 86_400_000);
  if (now - seen.getTime() < 60_000) return 'Last seen just now';
  if (days === 0) return `Last seen ${time}`;
  if (days === 1) return `Last seen yesterday ${time}`;
  return `Last seen ${seen.toLocaleDateString([], { day: 'numeric', month: 'short' })}`;
}

/** Marks this browser offline at once (signing out). */
export async function goOffline(userId: string) {
  if (demo) return;
  await supabase.rpc('device_offline', { device: webDeviceId(userId) });
}
