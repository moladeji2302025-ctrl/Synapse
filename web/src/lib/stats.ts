import type { Row } from './data';

/** One stretch of time in one app, in local time. */
export type Span = { app: string; start: number; end: number };

export type Stats = {
  todayMin: number; yesterdayMin: number;
  hours: number[];                     // minutes active in each hour today
  week: number[];                      // minutes per day, oldest first, today last
  top: { app: string; minutes: number }[];
  focusMin: number; focusApp: string | null;
};

const FOCUS_GAP = 2 * 60_000;
const DAY = 86_400_000;

/** Reads app_use events (payload: started, ended in Unix ms; or ts plus duration_s). */
export function spansFrom(rows: Row[]): Span[] {
  const out: Span[] = [];
  for (const r of rows) {
    const p = r.payload ?? {};
    const start = Number(p.started ?? Date.parse(r.ts));
    const end = Number(p.ended ?? start + Number(p.duration_s ?? 0) * 1000);
    const app = (r.app ?? p.package) as string | null;
    if (app && Number.isFinite(start) && Number.isFinite(end) && end > start) out.push({ app, start, end });
  }
  return out.sort((a, b) => a.start - b.start);
}

export function statsFrom(spans: Span[], now = new Date()): Stats {
  const today = new Date(now); today.setHours(0, 0, 0, 0);
  const t0 = today.getTime();
  const overlap = (s: Span, from: number, to: number) => Math.max(0, Math.min(s.end, to) - Math.max(s.start, from)) / 60_000;
  const hours = Array.from({ length: 24 }, (_, h) => spans.reduce((a, s) => a + overlap(s, t0 + h * 3_600_000, t0 + (h + 1) * 3_600_000), 0));
  const week = Array.from({ length: 7 }, (_, d) => spans.reduce((a, s) => a + overlap(s, t0 + (d - 6) * DAY, t0 + (d - 5) * DAY), 0));

  const todays = spans.map(s => ({ ...s, start: Math.max(s.start, t0), end: Math.min(s.end, t0 + DAY) })).filter(s => s.end > s.start);
  const per = new Map<string, number>();
  for (const s of todays) per.set(s.app, (per.get(s.app) ?? 0) + (s.end - s.start) / 60_000);
  const top = [...per].map(([app, minutes]) => ({ app, minutes })).sort((a, b) => b.minutes - a.minutes);

  // Longest focus: back-to-back sessions of one app with gaps under two minutes, joined.
  let best = 0, bestApp: string | null = null, run: Span | null = null;
  for (const s of todays) {
    if (run !== null && s.app === run.app && s.start - run.end <= FOCUS_GAP) run = { app: run.app, start: run.start, end: Math.max(run.end, s.end) };
    else run = s;
    const m = (run.end - run.start) / 60_000;
    if (m > best) { best = m; bestApp = run.app; }
  }
  return { todayMin: week[6], yesterdayMin: week[5], hours, week, top, focusMin: best, focusApp: bestApp };
}

/** "0m", "45m", "3h 05m". */
export function duration(minutes: number): string {
  const m = Math.round(minutes);
  return m < 60 ? `${m}m` : `${Math.floor(m / 60)}h ${String(m % 60).padStart(2, '0')}m`;
}

/** Change against yesterday in whole percent; null when there is nothing to compare. */
export const change = (today: number, yesterday: number) => (yesterday < 1 ? null : Math.round((today - yesterday) / yesterday * 100));

const NAMES: Record<string, string> = {
  chrome: 'Chrome', msedge: 'Edge', firefox: 'Firefox', code: 'VS Code', winword: 'Word', excel: 'Excel', powerpnt: 'PowerPoint',
  spotify: 'Spotify', discord: 'Discord', slack: 'Slack', zoom: 'Zoom', notion: 'Notion', explorer: 'File Explorer',
  whatsapp: 'WhatsApp', telegram: 'Telegram', youtube: 'YouTube', instagram: 'Instagram', gmail: 'Gmail', maps: 'Maps',
  camera: 'Camera', chrome_beta: 'Chrome', calendar: 'Calendar', photos: 'Photos', docs: 'Docs', drive: 'Drive',
};

/** A readable name for a process ("WINWORD.EXE") or an Android package ("com.google.android.youtube"). */
export function appName(app: string): string {
  const base = app.replace(/\.exe$/i, '');
  const last = base.includes('.') ? base.split('.').filter(p => !['android', 'app', 'apps', 'mobile'].includes(p)).pop() ?? base : base;
  const key = last.toLowerCase();
  return NAMES[key] ?? (last ? last[0].toUpperCase() + last.slice(1) : app);
}
