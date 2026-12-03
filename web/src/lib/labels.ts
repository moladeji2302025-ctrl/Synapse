// Plain names for what the database stores as codes.

export const LEVELS = ['suggest', 'ask_first', 'always'] as const;
export type Level = (typeof LEVELS)[number];
export const LEVEL_LABEL: Record<Level, string> = { suggest: 'Suggest', ask_first: 'Ask first', always: 'Always' };

const ACTIONS: Record<string, string> = {
  dnd_on: 'Do Not Disturb on', dnd_off: 'Do Not Disturb off',
  ringer_silent: 'Ringer silent', ringer_vibrate: 'Ringer vibrate', ringer_normal: 'Ringer on',
  brightness: 'Brightness', app_launch: 'Open app', alarm_set: 'Set alarm', timer_set: 'Set timer',
  sms_schedule: 'Send message', email_draft: 'Draft email', call_start: 'Call',
  media_pause: 'Pause media', media_play: 'Play media',
  whatsapp_send: 'Send WhatsApp', telegram_send: 'Send Telegram',
  pc_mute: 'Mute PC', pc_unmute: 'Unmute PC', pc_volume: 'PC volume',
  pc_wifi_on: 'PC Wi-Fi on', pc_wifi_off: 'PC Wi-Fi off',
  pc_bluetooth_on: 'PC Bluetooth on', pc_bluetooth_off: 'PC Bluetooth off',
  pc_launch: 'Open on PC', pc_lock: 'Lock PC', pc_media_pause: 'Pause on PC', pc_media_play: 'Play on PC',
  pc_focus_assist_on: 'PC Focus on', pc_focus_assist_off: 'PC Focus off',
  pc_open_file: 'Open file on PC', pc_open_url: 'Open link on PC',
};
export const actionLabel = (a: string) => ACTIONS[a] ?? a;
export const ALL_ACTIONS = Object.keys(ACTIONS);
export const PC_ACTIONS = ALL_ACTIONS.filter(a => a.startsWith('pc_'));
export const PHONE_ACTIONS = ALL_ACTIONS.filter(a => !a.startsWith('pc_'));

const OUTCOMES: Record<string, string> = {
  suggested: 'Suggested', asked: 'Asked', announced: 'Announced', accepted: 'Accepted',
  rejected: 'Declined', cancelled: 'Cancelled', executed: 'Done', undone: 'Undone',
  expired: 'Expired', failed: 'Failed', withheld: 'Held back', manual: 'Done by you',
};
export const outcomeLabel = (o: string | null) => (o ? OUTCOMES[o] ?? o : 'Waiting');

export const CATEGORY_GROUPS: { title: string; platform: 'android' | 'pc' | 'any'; items: [string, string][] }[] = [
  {
    title: 'Phone', platform: 'android', items: [
      ['app_use', 'Apps used'], ['screen_state', 'Screen on and off'], ['device_power', 'Power and unlocks'],
      ['notifications_meta', 'Notifications'], ['notifications_text', 'Notification text'],
      ['location', 'Location'], ['nearby_devices', 'Wi-Fi, Bluetooth, headphones'], ['movement', 'Movement'],
      ['media', 'Media playing'], ['alarms', 'Alarms'], ['installed_apps', 'Installed apps'],
      ['call_sms_meta', 'Calls and messages'], ['interruption_settings', 'Do Not Disturb and ringer'],
    ],
  },
  {
    title: 'PC', platform: 'pc', items: [
      ['pc_active_window', 'Active app and window'], ['pc_power_state', 'Start-up, sleep, lock'],
      ['pc_presence', 'Idle or active'], ['pc_programs', 'Programs'], ['pc_files', 'Files opened'],
      ['pc_network_devices', 'Networks and devices'], ['pc_media', 'Media playing'], ['pc_av_in_use', 'Mic and camera'],
    ],
  },
  { title: 'Accounts', platform: 'any', items: [['calendar', 'Calendar'], ['screen_companion', 'Screen companion']] },
];

/** "app:com.android.chrome" -> "Chrome"; "place:<id>" -> the place's label. */
export function activityLabel(activity: string, places: Map<string, string>): string {
  const [kind, ...rest] = activity.split(':');
  const value = rest.join(':');
  if (kind === 'place') return places.get(value) ?? 'A place';
  if (kind === 'app') return appLabel(value);
  if (kind === 'pc_app') return `${appLabel(value)} · PC`;
  return activity;
}

const SKIP = new Set(['com', 'org', 'net', 'android', 'app', 'apps', 'google', 'mobile', 'exe']);
export function appLabel(pkg: string): string {
  const last = pkg.split('.').filter(p => !SKIP.has(p.toLowerCase())).pop() ?? pkg;
  return last.charAt(0).toUpperCase() + last.slice(1);
}

export const WEEKDAYS = ['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'];

const pad = (n: number) => String(n).padStart(2, '0');
/** Task time buckets are two hours wide: bucket b covers 2b:00 to 2b+2:00 (as on the phone). */
export function bucketLabel(bucket: number | null): string {
  if (bucket == null) return 'Any time';
  return `${pad(bucket * 2)}:00–${pad((bucket * 2 + 2) % 24)}:00`;
}

export function time(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
}
export function dateTime(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleString([], { weekday: 'short', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
}
export const pct = (x: number | null | undefined) => (x == null ? '–' : `${Math.round(x * 100)}%`);
export const todayIso = () => new Date().toLocaleDateString('en-CA');
/** ISO weekday of today, Monday = 1. */
export const isoWeekday = (d = new Date()) => ((d.getDay() + 6) % 7) + 1;
