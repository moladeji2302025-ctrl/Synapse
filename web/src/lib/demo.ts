// Sample rows for looking at the dashboard before a Supabase project exists. Only in the dev
// server (`npm run dev`, then open /?demo); production builds never include this path.
export const demo = import.meta.env.DEV && new URLSearchParams(location.search).has('demo');

const at = (h: number, m = 0, dayOffset = 0) => { const d = new Date(); d.setDate(d.getDate() + dayOffset); d.setHours(h, m, 0, 0); return d.toISOString(); };
const wd = ((new Date().getDay() + 6) % 7) + 1;
const ago = (min: number) => new Date(Date.now() - min * 60_000).toISOString();

// A week of app use: a few sessions a day, so the charts have something to draw.
const session = (app: string, dayOffset: number, h: number, m: number, minutes: number) => {
  const start = new Date(); start.setDate(start.getDate() + dayOffset); start.setHours(h, m, 0, 0);
  const t = start.getTime();
  return { type: 'app_use', app, ts: start.toISOString(), payload: { started: t, ended: t + minutes * 60_000, duration_s: minutes * 60 } };
};
const usage = [-6, -5, -4, -3, -2, -1, 0].flatMap((d, i) => [
  session('code', d, 9, 10, 40 + i * 9), session('chrome', d, 10, 5, 25 + (i % 3) * 12), session('code', d, 11, 0, 20),
  session('com.whatsapp', d, 13, 15, 12 + i), session('spotify', d, 14, 0, 30), session('winword', d, 15, 10, 35 + (i % 2) * 20),
  session('chrome', d, 16, 30, 28),
].filter(s => d < 0 || new Date(s.ts).getTime() < Date.now()));

export const DEMO: Record<string, Record<string, unknown>[]> = {
  events: usage,
  places: [{ id: 'p1', label: 'Library' }, { id: 'p2', label: 'Hall' }, { id: 'p3', label: 'Lecture theatre' }],
  devices: [
    { id: 'd1', platform: 'android', name: 'Pixel 8', created_at: ago(9000), last_seen: ago(48), online_until: ago(43) },
    { id: 'd2', platform: 'pc', name: 'DESKTOP-A1', created_at: ago(8000), last_seen: ago(1), online_until: ago(-2) },
  ],
  plans: [{ plan_date: '', items: [
    { start: at(8, 30), end: at(9, 30), label: 'Gym', source: 'routine' },
    { start: at(13, 0), end: at(15, 0), label: 'Library', source: 'routine' },
    { start: at(19, 0), end: at(20, 0), label: 'Spotify', source: 'routine' },
  ], replanned_items: [
    { start: at(8, 30), end: at(9, 30), label: 'Gym', source: 'routine', state: 'skipped', planned_start: at(8, 30) },
    { start: at(13, 30), end: at(15, 30), label: 'Library', source: 'routine', state: 'moved', planned_start: at(13, 0) },
    { start: at(19, 0), end: at(20, 0), label: 'Spotify', source: 'routine', state: 'planned', planned_start: at(19, 0) },
  ] }],
  timetable_entries: [
    { id: 't1', title: 'Software Engineering', code: 'CSC 411', weekday: wd, start_time: '10:00:00', end_time: '12:00:00', location: 'LT 2' },
    { id: 't2', title: 'Data Mining', code: 'CSC 415', weekday: wd, start_time: '15:00:00', end_time: '17:00:00', location: 'Lab 3' },
  ],
  calendar_events: [{ title: 'Project meeting', starts_at: at(17, 30), ends_at: at(18, 15), location: null }],
  briefs: [{ id: 'b1', kind: 'morning', brief_date: '', created_at: ago(200), content: 'Software Engineering at 10:00 in LT 2, then Data Mining at 15:00.\nProject meeting at 17:30.\nThe library block after lunch is usually your quietest hour.' }],
  action_log: [
    { id: 'l1', at: ago(25), action: 'pc_mute', level: 'always', outcome: 'executed', device_id: 'd2', place_id: 'p1' },
    { id: 'l2', at: ago(120), action: 'dnd_on', level: 'ask_first', outcome: 'accepted', device_id: 'd1', place_id: 'p3' },
    { id: 'l3', at: ago(300), action: 'ringer_vibrate', level: 'suggest', outcome: 'rejected', device_id: 'd1', place_id: 'p2' },
  ],
  device_triggers: [{ id: 'x1', created_at: ago(25), action: 'pc_mute', source_device_id: 'd1', target_device_id: 'd2', outcome: 'executed', delivered_at: ago(25) }],
  task_rules: [
    { id: 'r1', action: 'dnd_on', place_id: 'p3', bucket: 5, calendar_busy: true, source: 'learned', confidence: 0.86, level: 'ask_first', max_level: 'always', verdict: 'confirmed', condition: {}, params: {} },
    { id: 'r2', action: 'pc_mute', place_id: 'p1', bucket: null, calendar_busy: null, source: 'user', level: 'always', max_level: 'always', verdict: null, target_device_id: 'd2', condition: { event: 'arrive' }, params: {} },
    { id: 'r3', action: 'ringer_vibrate', place_id: 'p2', bucket: 11, calendar_busy: null, source: 'learned', confidence: 0.71, level: 'suggest', max_level: 'ask_first', verdict: null, condition: {}, params: {} },
  ],
  routines: [
    { id: 'o1', activity: 'place:p1', weekday: wd, hour: 13, median_minute: 5, median_duration_min: 110, count: 6, confidence: 0.83, verdict: 'confirmed' },
    { id: 'o2', activity: 'app:com.spotify.music', weekday: wd, hour: 19, median_minute: 10, median_duration_min: 45, count: 5, confidence: 0.71, verdict: null },
  ],
  rule_dependencies: [],
  consent_settings: [
    { category: 'app_use', enabled: true }, { category: 'location', enabled: true }, { category: 'interruption_settings', enabled: true },
    { category: 'pc_active_window', enabled: true }, { category: 'pc_presence', enabled: true }, { category: 'calendar', enabled: true },
  ],
  guide_messages: [
    { id: 1, role: 'user', content: 'What do I have this afternoon?' },
    { id: 2, role: 'assistant', content: 'Data Mining 15:00–17:00 in Lab 3, then the project meeting at 17:30.' },
  ],
  documents: [{ id: 'f1', name: 'Timetable 2026.pdf', kind: 'timetable', status: 'read', created_at: ago(5000), storage_path: 'x' }],
  connector_accounts: [
    { id: 'c1', provider: 'ics_feed', account_label: 'timetable.example.edu', status: 'linked', last_sync: ago(14) },
    { id: 'c2', provider: 'webhook', account_label: 'Workouts', status: 'error', last_error: 'Recording for this connection is off', last_sync: null },
  ],
  rule_level_history: [{ id: 1, rule_id: 'r1', from_level: 'suggest', to_level: 'ask_first', reason: 'threshold', at: ago(2900) }],
  profiles: [{ user_id: 'demo', first_name: 'Ada', last_name: 'Obi', university: 'City University', course: 'Computer Science', year_of_study: '4', needs: ['planning', 'timekeeping'], devices: ['android', 'pc'], onboarded_at: ago(9000) }],
  user_settings: [{ timezone: 'Africa/Lagos', morning_brief: '07:00:00', evening_brief: '21:00:00', briefs_on: true }],
};
