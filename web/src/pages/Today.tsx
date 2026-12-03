import { useEffect, useMemo, useRef, useState } from 'react';
import { chime } from '../lib/chime';
import { useRows, usePlaces } from '../lib/data';
import { actionLabel, isoWeekday, outcomeLabel, time, todayIso } from '../lib/labels';
import { Face, type Mood } from '../face/FaceView';
import { Icon } from '../Icons';
import { DCard, HourChart, StatCard, TopApps } from '../components/Dash';
import { change, duration, appName, spansFrom, statsFrom } from '../lib/stats';
import { isOnline, presenceLabel, useNow } from '../lib/presence';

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
  // This week's app use (from every device that records it), re-read every minute.
  const [minute, setMinute] = useState(0);
  useEffect(() => { const t = setInterval(() => setMinute(m => m + 1), 60_000); return () => clearInterval(t); }, []);
  const weekStart = useMemo(() => { const d = new Date(); d.setHours(0, 0, 0, 0); d.setDate(d.getDate() - 6); return d.toISOString(); }, [today]);
  const usage = useRows('events', q => q.eq('type', 'app_use').gte('ts', weekStart).order('ts').limit(5000), [weekStart, minute]);
  const stats = useMemo(() => statsFrom(spansFrom(usage.rows)), [usage.rows]);
  const devices = useRows('devices', q => q.order('created_at'), [], true);
  const profile = useRows('profiles', q => q.limit(1));
  const first = (profile.rows[0]?.first_name as string | undefined) ?? '';
  const nowMs = useNow();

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

  const delta = change(stats.todayMin, stats.yesterdayMin);
  const online = devices.rows.filter(d => isOnline(d, nowMs)).length;
  const upcoming = blocks.filter(b => b.end > now && b.state !== 'skipped').length;
  const done = log.rows.filter(r => r.outcome === 'executed' || r.outcome === 'manual' || r.outcome === 'accepted').length;

  return (
    <div className="dash">
      <aside className="profile">
        <Face mood={mood} size={250} />
        <div className="hello">{greeting()}</div>
        <div className="who">{first}</div>
        <div className="when">{new Date().toLocaleDateString([], { weekday: 'long', day: 'numeric', month: 'long' })}</div>
        <div className="pchips">
          <div><b>{upcoming}</b><span>Planned</span></div>
          <div><b>{online}</b><span>Online</span></div>
          <div><b>{done}</b><span>Done</span></div>
        </div>
      </aside>

      <div className="dmain">
        <div className="stats">
          <StatCard filled label="Screen time" value={duration(stats.todayMin)} chip={delta === null ? 'Today' : `${delta >= 0 ? '+' : ''}${delta}% vs yesterday`} spark={stats.week} />
          <StatCard label="Longest focus" value={duration(stats.focusMin)} chip={stats.focusApp ? appName(stats.focusApp) : 'None yet'} delay={0.06} />
          <StatCard label="Apps used" value={String(stats.top.length)} chip="Today" delay={0.12} />
          <StatCard label="Done today" value={String(done)} chip={log.rows[0] ? `Last ${time(log.rows[0].at)}` : 'None yet'} delay={0.18} />
        </div>

        <div className="pair wide-left">
          <HourChart hours={stats.hours} />
          <TopApps apps={stats.top} />
        </div>

        <div className="pair wide-left">
          <DCard title="Today">
            {blocks.length === 0 && <div className="empty">Nothing planned</div>}
            <div className="tl">
              {blocks.map((b, i) => {
                const isNow = b.start <= now && now < b.end;
                const past = b.end <= now;
                return (
                  <div key={i} className={`tl-row${isNow ? ' now' : ''}${past ? ' past' : ''}${b.state === 'skipped' ? ' skipped' : ''}`} style={{ animationDelay: `${i * 0.05}s` }}>
                    <span className="tl-time">{time(b.start)}</span>
                    <span className="tl-dot" />
                    <div className="tl-body"><div>{b.label}</div><div className="muted small">{time(b.start)} – {time(b.end)}</div></div>
                    <span className={`tag${isNow ? ' now' : b.state === 'moved' ? ' warn' : ''}`}>{isNow ? 'Now' : b.state === 'moved' ? 'Moved' : b.state === 'skipped' ? 'Skipped' : b.source === 'routine' ? 'Usual' : b.source === 'class' ? 'Class' : 'Calendar'}</span>
                  </div>
                );
              })}
            </div>
          </DCard>
          <DCard title="Devices">
            {devices.rows.map(d => {
              const on = isOnline(d, nowMs);
              return (
                <div className="dev" key={d.id}>
                  <span className={`tile${on ? '' : ' off'}`}><Icon name="devices" /></span>
                  <div><div>{d.name || d.platform}</div><div className={`presence small${on ? ' on' : ''}`}>{presenceLabel(d, nowMs)}</div></div>
                </div>
              );
            })}
          </DCard>
        </div>

        {log.rows.length > 0 && (
          <DCard title="Done today">
            <table><tbody>
              {log.rows.map(r => (
                <tr key={r.id}><td className="muted" style={{ width: 80 }}>{time(r.at)}</td><td>{actionLabel(r.action)}</td><td style={{ textAlign: 'right' }}><span className={`tag ${r.outcome === 'executed' || r.outcome === 'accepted' || r.outcome === 'manual' ? 'good' : r.outcome === 'failed' ? 'bad' : 'warn'}`}>{outcomeLabel(r.outcome)}</span></td></tr>
              ))}
            </tbody></table>
          </DCard>
        )}
        {morning && <DCard title="Morning"><p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{morning.content}</p></DCard>}
        {evening && <DCard title="Evening"><p style={{ whiteSpace: 'pre-wrap', margin: 0 }}>{evening.content}</p></DCard>}
      </div>
    </div>
  );
}
