import { useState } from 'react';
import { chime } from '../lib/chime';
import { supabase } from '../lib/supabase';
import { useDevices, usePlaces, useRows, type Row } from '../lib/data';
import {
  ALL_ACTIONS, LEVELS, LEVEL_LABEL, PC_ACTIONS, actionLabel, activityLabel, bucketLabel, pct, WEEKDAYS, type Level,
} from '../lib/labels';

const rank = (l: Level) => LEVELS.indexOf(l);
const MOVE: Record<string, string> = { threshold: 'earned', cancel: 'cancelled', user: 'you' };
const stamp = () => new Date().toISOString();

/** Tasks (learned, seeded and added here) with their levels; learned routines with verdicts. */
export function Tasks({ userId }: { userId: string }) {
  const places = usePlaces();
  const devices = useDevices();
  const tasks = useRows('task_rules', q => q.eq('active', true).order('updated_at', { ascending: false }), [], true);
  const routines = useRows('routines', q => q.eq('active', true).order('weekday').order('hour'), [], true);
  const deps = useRows('rule_dependencies');
  // Why each level moved (rule_level_history, written by a trigger on task_rules).
  const history = useRows('rule_level_history', q => q.neq('reason', 'learned').order('at', { ascending: false }).limit(300), [], true);
  const lastMove = (id: string) => history.rows.find(h => h.rule_id === id);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function update(table: string, id: string, patch: Row) {
    chime('tap');
    const { error } = await supabase.from(table).update({ ...patch, edited_at: stamp() }).eq('id', id);
    setError(error?.message ?? null);
    if (table === 'task_rules') tasks.reload(); else routines.reload();
  }

  function setMax(t: Row, max: Level) {
    // The level never sits above the ceiling the user chose.
    const level = rank(t.level) > rank(max) ? max : t.level;
    update('task_rules', t.id, { max_level: max, level });
  }

  const deviceName = (id: string | null) => devices.rows.find(d => d.id === id)?.name ?? '';
  const taskName = (id: string) => { const t = tasks.rows.find(x => x.id === id); return t ? actionLabel(t.action) : 'Removed task'; };

  return (
    <>
      <div className="row"><h1 className="grow">Tasks</h1><button onClick={() => setAdding(a => !a)}>{adding ? 'Close' : 'Add task'}</button></div>
      {error && <div className="error">{error}</div>}
      {adding && <AddTask userId={userId} places={places} devices={devices.rows} tasks={tasks.rows} onDone={() => { setAdding(false); tasks.reload(); deps.reload(); }} />}

      <div className="card flush"><table>
        <thead><tr><th>Task</th><th>When</th><th>Now</th><th>Up to</th><th>Keep</th></tr></thead>
        <tbody>
          {tasks.rows.map(t => (
            <tr key={t.id}>
              <td>
                {actionLabel(t.action)}{t.params?.app ? ` · ${t.params.app}` : ''}
                {t.target_device_id && <span className="muted small"> · {deviceName(t.target_device_id)}</span>}
                <div className="muted small">
                  {t.source === 'learned' ? `Learned · ${pct(t.confidence)}` : t.source === 'user' ? 'Added' : 'Starter'}
                  {deps.rows.filter(d => d.rule_id === t.id).map(d => ` · after ${taskName(d.needs_rule_id)}`).join('')}
                </div>
              </td>
              <td>
                {t.place_id ? places.get(t.place_id) ?? 'A place' : 'Anywhere'} · {bucketLabel(t.bucket)}
                {t.calendar_busy != null && <div className="muted small">{t.calendar_busy ? 'During calendar events' : 'Outside calendar events'}</div>}
                {t.condition?.event && <div className="muted small">{conditionLabel(t.condition)}</div>}
              </td>
              <td>
                {LEVEL_LABEL[t.level as Level]}
                {t.locked_until && new Date(t.locked_until) > new Date() && <div className="muted small">Held until {new Date(t.locked_until).toLocaleDateString()}</div>}
                {(() => { const m = lastMove(t.id); return m && <div className="muted small" title={new Date(m.at).toLocaleString()}>{LEVEL_LABEL[m.from_level as Level]} → {LEVEL_LABEL[m.to_level as Level]} · {MOVE[m.reason]}</div>; })()}
              </td>
              <td>
                <div className="chips">
                  {LEVELS.map(l => <button key={l} className="chip" aria-pressed={t.max_level === l} onClick={() => setMax(t, l)}>{LEVEL_LABEL[l]}</button>)}
                </div>
              </td>
              <td>
                <div className="chips">
                  <button className="chip" aria-pressed={t.verdict === 'confirmed'} onClick={() => update('task_rules', t.id, { verdict: 'confirmed' })}>Yes</button>
                  <button className="chip" aria-pressed={t.verdict === 'rejected'} onClick={() => update('task_rules', t.id, { verdict: 'rejected', active: false })}>No</button>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table></div>

      <h2>Routines</h2>
      <div className="card flush"><table>
        <thead><tr><th>Routine</th><th>When</th><th>Seen</th><th>Right?</th></tr></thead>
        <tbody>
          {routines.rows.map(r => (
            <tr key={r.id}>
              <td>{activityLabel(r.activity, places)}</td>
              <td>{WEEKDAYS[r.weekday - 1]} {String(r.hour).padStart(2, '0')}:{String(r.median_minute).padStart(2, '0')} · {r.median_duration_min} min</td>
              <td>{r.count}× · {pct(r.confidence)}</td>
              <td>
                <div className="chips">
                  <button className="chip" aria-pressed={r.verdict === 'confirmed'} onClick={() => update('routines', r.id, { verdict: 'confirmed' })}>Yes</button>
                  <button className="chip" aria-pressed={r.verdict === 'rejected'} onClick={() => update('routines', r.id, { verdict: 'rejected' })}>No</button>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table></div>
    </>
  );
}

const EVENTS: Record<string, string> = {
  arrive: 'On arrival', leave: 'On leaving', pc_locked: 'When the PC locks', pc_unlocked: 'When the PC unlocks',
  pc_idle: 'When the PC goes idle', pc_active: 'When the PC is used again', headphones_on: 'Headphones connected',
  headphones_off: 'Headphones disconnected', charging: 'When charging starts', class_start: 'When a class starts',
  class_end: 'When a class ends', meeting_start: 'When the mic or camera turns on',
};
export const conditionLabel = (c: Row) => EVENTS[c.event] ?? c.event;

/** What each action needs, as [params key, field label]. */
const FIELDS: Record<string, [string, string][]> = {
  pc_volume: [['value', 'Volume (0–100)']], brightness: [['value', 'Brightness (0–100)']],
  pc_launch: [['app', 'App name']], app_launch: [['app', 'App name']],
  pc_open_url: [['url', 'Link']], pc_open_file: [['file', 'File name']],
  alarm_set: [['time', 'Time (HH:MM)']], timer_set: [['minutes', 'Minutes']],
  sms_schedule: [['to', 'Number'], ['text', 'Message']],
  whatsapp_send: [['to', 'Number with country code'], ['text', 'Message']],
  telegram_send: [['to', 'Username or number'], ['text', 'Message']],
  email_draft: [['to', 'Email'], ['subject', 'Subject'], ['text', 'Message']],
  call_start: [['to', 'Number']],
};

function AddTask({ userId, places, devices, tasks, onDone }: {
  userId: string; places: Map<string, string>; devices: Row[]; tasks: Row[]; onDone: () => void;
}) {
  const [action, setAction] = useState('pc_mute');
  const [target, setTarget] = useState<string>('');
  const [place, setPlace] = useState('');
  const [bucket, setBucket] = useState('');
  const [event, setEvent] = useState('');
  const [values, setValues] = useState<Record<string, string>>({});
  const [max, setMax] = useState<Level>('ask_first');
  const [after, setAfter] = useState('');
  const [error, setError] = useState<string | null>(null);

  const pcs = devices.filter(d => d.platform === 'pc');
  const phones = devices.filter(d => d.platform === 'android');
  const forPc = PC_ACTIONS.includes(action);
  const options = forPc ? pcs : phones;
  const fields = FIELDS[action] ?? [];

  async function save() {
    setError(null);
    const params: Row = {};
    for (const [key, label] of fields) {
      const v = (values[key] ?? '').trim();
      if (!v) { setError(label); return; }
      params[key] = /^\d+$/.test(v) && key !== 'to' ? Number(v) : v;
    }
    const id = crypto.randomUUID();
    const { error } = await supabase.from('task_rules').insert({
      id, user_id: userId, action, source: 'user',
      target_device_id: target || options[0]?.id || null,
      place_id: place || null, bucket: bucket === '' ? null : Number(bucket),
      condition: event ? { event } : {}, params,
      level: max === 'always' ? 'ask_first' : max, max_level: max, edited_at: stamp(),
    });
    if (error) { setError(error.message); chime('soft'); return; }
    if (after) {
      const { error: e2 } = await supabase.from('rule_dependencies').insert({ user_id: userId, rule_id: id, needs_rule_id: after });
      if (e2) { setError(e2.message); return; }
    }
    chime('done');
    onDone();
  }

  return (
    <div className="card" style={{ margin: '12px 0 20px' }}>
      <div className="row">
        <select value={action} onChange={e => { setAction(e.target.value); setTarget(''); setValues({}); }}>
          {ALL_ACTIONS.map(a => <option key={a} value={a}>{actionLabel(a)}</option>)}
        </select>
        {fields.map(([key, label]) => (
          <input key={key} placeholder={label} value={values[key] ?? ''} className={key === 'text' ? 'grow' : undefined}
            onChange={e => setValues({ ...values, [key]: e.target.value })} />
        ))}
        <select value={target} onChange={e => setTarget(e.target.value)}>
          {options.map(d => <option key={d.id} value={d.id}>{d.name || d.platform}</option>)}
        </select>
      </div>
      <div className="row" style={{ marginTop: 10 }}>
        <select value={event} onChange={e => setEvent(e.target.value)}>
          <option value="">At a place or time</option>
          {Object.entries(EVENTS).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
        </select>
        <select value={place} onChange={e => setPlace(e.target.value)}>
          <option value="">Anywhere</option>
          {[...places].map(([id, label]) => <option key={id} value={id}>{label}</option>)}
        </select>
        <select value={bucket} onChange={e => setBucket(e.target.value)}>
          <option value="">Any time</option>
          {Array.from({ length: 12 }, (_, i) => i).map(b => <option key={b} value={b}>{bucketLabel(b)}</option>)}
        </select>
        <select value={after} onChange={e => setAfter(e.target.value)}>
          <option value="">No earlier task</option>
          {tasks.map(t => <option key={t.id} value={t.id}>After: {actionLabel(t.action)}</option>)}
        </select>
      </div>
      <div className="row" style={{ marginTop: 10 }}>
        <span className="muted">Up to</span>
        <div className="chips">{LEVELS.map(l => <button key={l} className="chip" aria-pressed={max === l} onClick={() => setMax(l)}>{LEVEL_LABEL[l]}</button>)}</div>
        <span className="grow" />
        {error && <span className="error">{error}</span>}
        <button onClick={save} disabled={options.length === 0}>Save</button>
      </div>
    </div>
  );
}
