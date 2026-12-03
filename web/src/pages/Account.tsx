import { useState } from 'react';
import { chime, setSound, soundOn } from '../lib/chime';
import { callFunction, supabase } from '../lib/supabase';
import { useRows } from '../lib/data';
import { goOffline } from '../lib/presence';

// Every table a user owns. Export reads each in pages through RLS, so it holds only their rows.
const TABLES = [
  'devices', 'consent_settings', 'consent_audit', 'events', 'places', 'routines', 'task_rules',
  'rule_dependencies', 'action_log', 'device_triggers', 'plans', 'documents', 'timetable_entries',
  'connector_accounts', 'calendar_events', 'guide_messages', 'briefs', 'user_settings',
  'rule_level_history', 'export_jobs', 'embeddings', 'profiles',
];

async function readAll(table: string) {
  const out: unknown[] = [];
  for (let from = 0; ; from += 1000) {
    const { data, error } = await supabase.from(table).select('*').range(from, from + 999);
    if (error) throw new Error(`${table}: ${error.message}`);
    out.push(...(data ?? []));
    if (!data || data.length < 1000) return out;
  }
}

/** Export, delete, sign out. */
export function Account(_: { userId: string }) {
  const [state, setState] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function exportAll() {
    setBusy(true);
    setState(null);
    // Each export is recorded (export_jobs); the record is part of the export itself.
    const job = await supabase.from('export_jobs').insert({ user_id: _.userId, client: 'web' }).select('id').single();
    try {
      const data: Record<string, unknown> = { exported_at: new Date().toISOString() };
      let rows = 0;
      for (const t of TABLES) { const r = await readAll(t); data[t] = r; rows += r.length; }
      if (job.data) await supabase.from('export_jobs').update({ status: 'done', finished_at: new Date().toISOString(), tables: TABLES.length, rows }).eq('id', job.data.id);
      const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = `synapse-export-${new Date().toISOString().slice(0, 10)}.json`;
      a.click();
      URL.revokeObjectURL(a.href);
    } catch (e: any) {
      setState(e.message ?? String(e));
      if (job.data) await supabase.from('export_jobs').update({ status: 'failed', finished_at: new Date().toISOString() }).eq('id', job.data.id);
    }
    setBusy(false);
  }

  async function deleteAll() {
    if (!confirm('Delete the account and everything recorded, on every device and on the server?')) return;
    setBusy(true);
    try {
      await callFunction('delete-account');
      await supabase.auth.signOut();
    } catch (e: any) { setState(e.message ?? String(e)); setBusy(false); }
  }

  return (
    <>
      <h1>Account</h1>
      <div className="row">
        <button onClick={exportAll} disabled={busy}>Export</button>
        <button className="quiet" onClick={() => goOffline(_.userId).finally(() => supabase.auth.signOut())}>Sign out</button>
        <span className="grow" />
        <button className="danger" onClick={deleteAll} disabled={busy}>Delete</button>
      </div>
      {state && <p className="error">{state}</p>}
      <Profile userId={_.userId} />
      <Briefs userId={_.userId} />
    </>
  );
}

function SoundSwitch() {
  const [on, setOn] = useState(soundOn());
  return (
    <label className="row"><input type="checkbox" checked={on} onChange={e => { setSound(e.target.checked); setOn(e.target.checked); if (e.target.checked) chime('done'); }} /> Chimes</label>
  );
}

function Briefs({ userId }: { userId: string }) {
  const settings = useRows('user_settings', q => q.eq('user_id', userId));
  const s = settings.rows[0];
  async function save(patch: Record<string, unknown>) {
    await supabase.from('user_settings').upsert({ user_id: userId, timezone: s?.timezone ?? Intl.DateTimeFormat().resolvedOptions().timeZone, ...patch, updated_at: new Date().toISOString() });
    settings.reload();
  }
  if (!s) return null;
  return (
    <>
      <h2>Briefs</h2>
      <div className="row">
        <label className="row"><input type="checkbox" checked={s.briefs_on} onChange={e => save({ briefs_on: e.target.checked })} /> On</label>
        <label className="row">Morning <input type="time" step={3600} value={s.morning_brief.slice(0, 5)} onChange={e => save({ morning_brief: e.target.value })} /></label>
        <label className="row">Evening <input type="time" step={3600} value={s.evening_brief.slice(0, 5)} onChange={e => save({ evening_brief: e.target.value })} /></label>
        <span className="muted small">{s.timezone}</span>
      </div>
      <h2>Sound</h2>
      <SoundSwitch />
    </>
  );
}

const NEED_LABEL: Record<string, string> = {
  planning: 'Planning', timekeeping: 'Keeping time', remembering: 'Remembering', starting: 'Getting started', focus: 'Focus', other: 'Other',
};

/** What onboarding captured; Edit runs onboarding again with the answers filled in. */
function Profile({ userId }: { userId: string }) {
  const profile = useRows('profiles', q => q.eq('user_id', userId));
  const p = profile.rows[0];
  if (!p) return null;
  async function edit() {
    await supabase.from('profiles').update({ onboarded_at: null, updated_at: new Date().toISOString() }).eq('user_id', userId);
    location.reload();
  }
  return (
    <>
      <h2>Profile</h2>
      <div className="card row">
        <div className="grow">
          <strong>{[p.first_name, p.last_name].filter(Boolean).join(' ') || '—'}</strong>
          <div className="muted small">{[p.course, p.university].filter(Boolean).join(' · ')}</div>
          <div className="row" style={{ gap: 6, marginTop: 8 }}>{(p.needs ?? []).map((n: string) => <span key={n} className="tag">{NEED_LABEL[n] ?? n}</span>)}</div>
        </div>
        <button className="quiet" onClick={edit}>Edit</button>
      </div>
    </>
  );
}
