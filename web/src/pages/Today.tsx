import { useEffect, useMemo, useRef } from 'react';
import { chime } from '../lib/chime';
import { useRows, usePlaces } from '../lib/data';
import { actionLabel, isoWeekday, outcomeLabel, time, todayIso } from '../lib/labels';
import { Face, type Mood } from '../face/FaceView';
import { Terrain } from '../components/Terrain';

const greeting = () => {
  const h = new Date().getHours();
  return h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
};

type Block = { start: string; end: string; label: string; source: string; confidence?: number | null; state?: string };

/** Today: the plan, classes, calendar, the brief and what was done today. */
export function Today(_: { userId: string }) {
  const today = todayIso();
  const dayStart = useMemo(() => { const d = new Date(); d.setHours(0, 0, 0, 0); return d.toISOString(); }, [today]);
  const dayEnd = useMemo(() => { const d = new Date(); d.setHours(24, 0, 0, 0); return d.toISOString(); }, [today]);

  const plan = useRows('plans', q => q.eq('plan_date', today), [today], true);
  const brief = useRows('briefs', q => q.eq('brief_date', today).order('created_at'), [today], true);
  const classes = useRows('timetable_entries', q => q.eq('weekday', isoWeekday()).eq('active', true).order('start_time'), [today]);
  const calendar = useRows('calendar_events', q => q.gte('starts_at', dayStart).lt('starts_at', dayEnd).order('starts_at'), [dayStart]);
  const log = useRows('action_log', q => q.gte('at', dayStart).order('at', { ascending: false }).limit(20), [dayStart], true);
  usePlaces();

  const blocks = useMemo<Block[]>(() => {
    const out: Block[] = [];
    // The phone's replanned day when there is one (late or skipped blocks moved), else the morning plan.
    const row = plan.rows[0];
    const items = ((row?.replanned_items?.length ? row.replanned_items : row?.items) ?? []) as any[];
    for (const item of items) out.push({ start: item.start, end: item.end, label: item.label, source: item.source, confidence: item.confidence, state: item.state });
    const base = new Date(); base.setHours(0, 0, 0, 0);
    const at = (t: string) => { const [h, m] = t.split(':').map(Number); const d = new Date(base); d.setHours(h, m); return d.toISOString(); };
    for (const c of classes.rows) {
      const start = at(c.start_time);
      if (!out.some(b => b.start === start && b.label === c.title)) out.push({ start, end: at(c.end_time), label: c.title + (c.location ? ` · ${c.location}` : ''), source: 'class' });
    }
    for (const e of calendar.rows) {
      if (!out.some(b => b.start === e.starts_at)) out.push({ start: e.starts_at, end: e.ends_at, label: e.title ?? 'Busy', source: 'calendar' });
    }
    return out.sort((a, b) => a.start.localeCompare(b.start));
  }, [plan.rows, classes.rows, calendar.rows]);

  const loading = plan.loading || classes.loading;
  const latest = log.rows[0];
  const mood: Mood = loading ? 'syncing'
    : latest && Date.now() - new Date(latest.at).getTime() < 120_000 && latest.outcome === 'executed' ? 'happy'
    : latest?.outcome === 'failed' ? 'concerned' : 'idle';
  // A soft chime when something is done while the page is open.
  const seen = useRef<string | null>(null);
  useEffect(() => {
    if (!latest) return;
    if (seen.current && seen.current !== latest.id) chime(latest.outcome === 'executed' || latest.outcome === 'manual' ? 'done' : latest.outcome === 'asked' || latest.outcome === 'announced' ? 'prompt' : 'soft');
    seen.current = latest.id;
  }, [latest?.id]);
  const now = new Date().toISOString();
  const morning = brief.rows.find(b => b.kind === 'morning');
  const evening = brief.rows.find(b => b.kind === 'evening');

  return (
    <>
      <div className="hero">
        <Face mood={mood} size={150} />
        <div>
          <span className="eyebrow">{new Date().toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'short' })}</span>
          <h1>{greeting()}</h1>
          {morning && <p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{morning.content}</p>}
        </div>
      </div>
      {blocks.length > 0 && <Terrain blocks={blocks.filter(b => b.state !== 'skipped')} />}

      <h2>Plan</h2>
      <div className="timeline">
        {blocks.map((b, i) => (
          <div key={i} className={`block${b.start <= now && now < b.end ? ' now' : ''}${b.state === 'skipped' ? ' skipped' : ''}`}>
            <span className="muted">{time(b.start)}–{time(b.end)}</span>
            <span>{b.label}</span>
            <span className={`tag${b.state === 'moved' ? ' warn' : ''}`}>{b.state === 'moved' ? 'Moved' : b.state === 'skipped' ? 'Skipped' : b.source === 'routine' ? 'Usual' : b.source === 'class' ? 'Class' : 'Calendar'}</span>
          </div>
        ))}
      </div>

      {log.rows.length > 0 && <>
        <h2>Done today</h2>
        <div className="card flush"><table><tbody>
          {log.rows.map(r => (
            <tr key={r.id}><td className="muted" style={{ width: 80 }}>{time(r.at)}</td><td>{actionLabel(r.action)}</td><td style={{ textAlign: 'right' }}><span className={`tag ${r.outcome === 'executed' || r.outcome === 'accepted' || r.outcome === 'manual' ? 'good' : r.outcome === 'failed' ? 'bad' : 'warn'}`}>{outcomeLabel(r.outcome)}</span></td></tr>
          ))}
        </tbody></table></div>
      </>}

      {evening && <>
        <h2>Evening</h2>
        <p style={{ whiteSpace: 'pre-wrap' }}>{evening.content}</p>
      </>}
    </>
  );
}
