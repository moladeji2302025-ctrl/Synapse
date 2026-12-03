import { useState } from 'react';
import { chime } from '../lib/chime';
import { callFunction, supabase } from '../lib/supabase';
import { useRows, type Row } from '../lib/data';
import { dateTime, WEEKDAYS } from '../lib/labels';

/** Documents the user gives the system, the timetable read from them, and linked accounts. */
export function Documents({ userId }: { userId: string }) {
  const docs = useRows('documents', q => q.order('created_at', { ascending: false }), [], true);
  const entries = useRows('timetable_entries', q => q.eq('active', true).order('weekday').order('start_time'), [], true);
  const accounts = useRows('connector_accounts', q => q, [], true);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function upload(file: File, kind: string) {
    setError(null);
    setBusy(file.name);
    const id = crypto.randomUUID();
    const path = `${userId}/${id}/${file.name.replace(/[^\w.\- ]/g, '_')}`;
    try {
      const up = await supabase.storage.from('documents').upload(path, file, { contentType: file.type });
      if (up.error) throw up.error;
      const ins = await supabase.from('documents').insert({ id, user_id: userId, name: file.name, kind, storage_path: path, mime: file.type, size_bytes: file.size });
      if (ins.error) throw ins.error;
      await docs.reload();
      if (kind === 'timetable') await callFunction('read-document', { document_id: id });
      chime('done');
    } catch (e: any) {
      setError(e.message ?? String(e));
    }
    setBusy(null);
    docs.reload();
    entries.reload();
  }

  async function removeDoc(d: Row) {
    if (!confirm(`Delete ${d.name}?`)) return;
    await supabase.storage.from('documents').remove([d.storage_path]);
    await supabase.from('documents').delete().eq('id', d.id);
    docs.reload();
  }

  async function readAgain(d: Row) {
    setBusy(d.name);
    try { await callFunction('read-document', { document_id: d.id }); } catch (e: any) { setError(e.message ?? String(e)); }
    setBusy(null);
    docs.reload();
    entries.reload();
  }

  async function link() {
    try {
      const { url } = await callFunction<{ url: string }>('google-connect', { return_to: location.origin + location.pathname + '#documents' });
      location.href = url;
    } catch (e: any) { setError(e.message ?? String(e)); }
  }

  async function sync() {
    setBusy('calendar');
    try { await callFunction('calendar-sync', {}); } catch (e: any) { setError(e.message ?? String(e)); }
    setBusy(null);
    accounts.reload();
  }

  async function unlink(a: Row) {
    if (!confirm('Unlink this calendar?')) return;
    await callFunction('google-connect', { unlink: a.id }).catch(() => supabase.from('connector_accounts').delete().eq('id', a.id));
    accounts.reload();
  }

  const google = accounts.rows.find(a => a.provider === 'google_calendar');

  return (
    <>
      <h1>Documents</h1>
      {error && <div className="error">{error}</div>}
      <div className="row">
        <label className="row"><span>Timetable</span><input type="file" accept=".pdf,image/*,.txt,.csv,.docx" disabled={!!busy} onChange={e => e.target.files?.[0] && upload(e.target.files[0], 'timetable')} /></label>
        <label className="row"><span>Other</span><input type="file" disabled={!!busy} onChange={e => e.target.files?.[0] && upload(e.target.files[0], 'other')} /></label>
        {busy && <span className="muted">{busy}…</span>}
      </div>
      <div className="card flush"><table style={{ marginTop: 12 }}>
        <tbody>
          {docs.rows.map(d => (
            <tr key={d.id}>
              <td>{d.name}<div className="muted small">{dateTime(d.created_at)}</div></td>
              <td><span className={`tag ${d.status === 'read' ? 'good' : d.status === 'failed' ? 'bad' : ''}`}>{{ uploaded: 'Uploaded', reading: 'Reading', read: 'Read', failed: 'Could not read' }[d.status as string]}</span></td>
              <td style={{ textAlign: 'right' }}>
                {d.kind === 'timetable' && <button className="quiet" onClick={() => readAgain(d)}>Read again</button>}
                <button className="quiet" onClick={() => removeDoc(d)}>Delete</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table></div>

      <h2>Timetable</h2>
      <Timetable userId={userId} rows={entries.rows} reload={entries.reload} />

      <h2>Connections</h2>
      {google
        ? <div className="row"><span>Google Calendar · {google.account_label}</span><span className="muted small">{google.last_sync ? dateTime(google.last_sync) : ''}</span>
            <button className="quiet" onClick={sync} disabled={busy === 'calendar'}>Sync</button><button className="quiet" onClick={() => unlink(google)}>Unlink</button></div>
        : <button onClick={link}>Link Google Calendar</button>}
      <Connections rows={accounts.rows.filter(a => a.provider !== 'google_calendar')} reload={accounts.reload} />
    </>
  );
}

function Timetable({ userId, rows, reload }: { userId: string; rows: Row[]; reload: () => void }) {
  const [draft, setDraft] = useState({ title: '', weekday: 1, start_time: '09:00', end_time: '11:00', location: '' });
  const [error, setError] = useState<string | null>(null);

  async function add() {
    if (!draft.title.trim()) return;
    const { error } = await supabase.from('timetable_entries').insert({ ...draft, user_id: userId, location: draft.location || null });
    setError(error?.message ?? null);
    if (!error) setDraft(d => ({ ...d, title: '', location: '' }));
    reload();
  }
  async function remove(id: string) {
    await supabase.from('timetable_entries').delete().eq('id', id);
    reload();
  }

  return (
    <>
      <div className="card flush"><table>
        <tbody>
          {rows.map(r => (
            <tr key={r.id}>
              <td style={{ width: 60 }}>{WEEKDAYS[r.weekday - 1]}</td>
              <td style={{ width: 130 }} className="muted">{r.start_time.slice(0, 5)}–{r.end_time.slice(0, 5)}</td>
              <td>{r.title}{r.code ? ` (${r.code})` : ''}</td>
              <td className="muted">{r.location}</td>
              <td style={{ textAlign: 'right' }}><button className="quiet" onClick={() => remove(r.id)}>Remove</button></td>
            </tr>
          ))}
        </tbody>
      </table></div>
      <div className="row" style={{ marginTop: 10 }}>
        <input placeholder="Class" value={draft.title} onChange={e => setDraft({ ...draft, title: e.target.value })} />
        <select value={draft.weekday} onChange={e => setDraft({ ...draft, weekday: Number(e.target.value) })}>{WEEKDAYS.map((w, i) => <option key={w} value={i + 1}>{w}</option>)}</select>
        <input type="time" value={draft.start_time} onChange={e => setDraft({ ...draft, start_time: e.target.value })} />
        <input type="time" value={draft.end_time} onChange={e => setDraft({ ...draft, end_time: e.target.value })} />
        <input placeholder="Room" value={draft.location} onChange={e => setDraft({ ...draft, location: e.target.value })} />
        <button onClick={add}>Add</button>
        {error && <span className="error">{error}</span>}
      </div>
    </>
  );
}

const KIND: Record<string, string> = { ics_feed: 'Calendar feed', json_api: 'JSON', mcp: 'MCP', webhook: 'Webhook', import: 'Import' };

/** Feeds, JSON endpoints, MCP tools, webhooks and imports (connector-link, connector-pull, import-data). */
function Connections({ rows, reload }: { rows: Row[]; reload: () => void }) {
  const [kind, setKind] = useState('ics_feed');
  const [form, setForm] = useState({ url: '', token: '', tool: '', label: '' });
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [hook, setHook] = useState<{ webhook_url: string; secret: string } | null>(null);

  async function run(key: string, f: () => Promise<unknown>) {
    setBusy(key); setError(null);
    try { await f(); chime('done'); } catch (e: any) { setError(e.message ?? String(e)); chime('soft'); }
    setBusy(null); reload();
  }

  const add = () => run('add', async () => {
    const out = await callFunction<any>('connector-link', {
      provider: kind, url: form.url.trim() || undefined, token: form.token || undefined,
      tool: form.tool.trim() || undefined, label: form.label.trim() || undefined,
    });
    if (out.error) throw new Error(out.error);
    if (out.secret) setHook({ webhook_url: out.webhook_url, secret: out.secret });
    setForm({ url: '', token: '', tool: '', label: '' });
  });

  const importFile = (file: File) => run('import', async () => {
    if (file.size > 2 * 1024 * 1024) throw new Error('The file is too large');
    await callFunction('import-data', { name: file.name, text: await file.text() });
  });

  const remove = (a: Row) => { if (confirm(`Remove ${a.account_label ?? KIND[a.provider]}?`)) run(a.id, () => callFunction('connector-link', { unlink: a.id })); };

  return (
    <>
      {rows.length > 0 && <div className="card flush"><table style={{ marginTop: 12 }}><tbody>
        {rows.map(a => (
          <tr key={a.id}>
            <td>{a.account_label}<div className="muted small">{KIND[a.provider]}{a.last_sync ? ` · ${dateTime(a.last_sync)}` : ''}</div></td>
            <td>{a.status === 'error' && <span className="tag bad" title={a.last_error ?? ''}>{a.last_error ?? 'Error'}</span>}</td>
            <td style={{ textAlign: 'right' }}>
              {['ics_feed', 'json_api', 'mcp'].includes(a.provider) && <button className="quiet" disabled={busy === a.id} onClick={() => run(a.id, () => callFunction('connector-pull', { account_id: a.id }))}>Sync</button>}
              <button className="quiet" disabled={busy === a.id} onClick={() => remove(a)}>Remove</button>
            </td>
          </tr>
        ))}
      </tbody></table></div>}

      {hook && <div className="card" style={{ marginTop: 12 }}>
        <div className="row"><span className="muted small">URL</span><code className="grow">{hook.webhook_url}</code><button className="quiet" onClick={() => navigator.clipboard.writeText(hook.webhook_url)}>Copy</button></div>
        <div className="row"><span className="muted small">Secret</span><code className="grow">{hook.secret}</code><button className="quiet" onClick={() => navigator.clipboard.writeText(hook.secret)}>Copy</button></div>
        <div className="row"><span className="grow" /><button className="quiet" onClick={() => setHook(null)}>Done</button></div>
      </div>}

      <div className="row" style={{ marginTop: 12 }}>
        <select value={kind} onChange={e => setKind(e.target.value)}>
          {['ics_feed', 'json_api', 'mcp', 'webhook'].map(k => <option key={k} value={k}>{KIND[k]}</option>)}
        </select>
        {kind !== 'webhook' && <input className="grow" placeholder="https://" value={form.url} onChange={e => setForm({ ...form, url: e.target.value })} />}
        {(kind === 'json_api' || kind === 'mcp') && <input type="password" autoComplete="off" placeholder="Token" value={form.token} onChange={e => setForm({ ...form, token: e.target.value })} />}
        {kind === 'mcp' && <input placeholder="Tool" value={form.tool} onChange={e => setForm({ ...form, tool: e.target.value })} />}
        <input placeholder="Name" value={form.label} onChange={e => setForm({ ...form, label: e.target.value })} />
        <button onClick={add} disabled={busy === 'add' || (kind !== 'webhook' && !form.url.trim()) || (kind === 'mcp' && !form.tool.trim())}>Link</button>
      </div>
      <div className="row" style={{ marginTop: 10 }}>
        <label className="row"><span>Import</span><input type="file" accept=".ics,.csv,.json" disabled={busy === 'import'} onChange={e => { const f = e.target.files?.[0]; if (f) importFile(f); e.target.value = ''; }} /></label>
        {busy && <span className="muted">…</span>}
        {error && <span className="error">{error}</span>}
      </div>
    </>
  );
}
