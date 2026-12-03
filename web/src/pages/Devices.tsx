import { useState } from 'react';
import { chime } from '../lib/chime';
import { supabase } from '../lib/supabase';
import { useRows, type Row } from '../lib/data';
import { isOnline, presenceLabel, useNow, webDeviceId } from '../lib/presence';
import { CATEGORY_GROUPS, PC_ACTIONS, PHONE_ACTIONS, actionLabel, LEVELS, LEVEL_LABEL, type Level } from '../lib/labels';

/**
 * Devices, what each kind records, and sending an action to one now. Recording switches are
 * changed on the device that records; here they can only be turned off (the device adopts it on
 * its next upload, and the database refuses anything recorded under a category that is off).
 */
export function Devices({ userId }: { userId: string }) {
  // Live: each device's check-ins arrive over Realtime (0009); useNow flips Online to Last seen.
  const devices = useRows('devices', q => q.order('created_at'), [], true);
  const now = useNow();
  const here = webDeviceId(userId);
  const consent = useRows('consent_settings', q => q, [], true);
  const enabled = new Map(consent.rows.map(r => [r.category as string, r.enabled as boolean]));
  const [error, setError] = useState<string | null>(null);

  async function turnOff(category: string) {
    chime('soft');
    const { error } = await supabase.from('consent_settings').upsert({ user_id: userId, category, enabled: false, updated_at: new Date().toISOString() });
    setError(error?.message ?? null);
    consent.reload();
  }

  async function remove(d: Row) {
    if (!confirm(`Remove ${d.name || d.platform}?`)) return;
    const { error } = await supabase.from('devices').delete().eq('id', d.id);
    setError(error?.message ?? null);
    devices.reload();
  }

  return (
    <>
      <h1>Devices</h1>
      {error && <div className="error">{error}</div>}
      <div className="card flush"><table>
        <thead><tr><th>Device</th><th>Kind</th><th>Status</th><th /></tr></thead>
        <tbody>
          {devices.rows.map(d => (
            <tr key={d.id}>
              <td>{d.name || '—'}{d.id === here && <span className="muted small"> · This browser</span>}</td>
              <td>{d.platform === 'pc' ? 'PC' : d.platform === 'android' ? 'Phone' : 'Web'}</td>
              <td><span className={`presence${isOnline(d, now) ? ' on' : ''}`}>{presenceLabel(d, now)}</span></td>
              <td style={{ textAlign: 'right' }}>
                {d.platform !== 'web' && <SendNow userId={userId} device={d} />}
                <button className="quiet" onClick={() => remove(d)}>Remove</button>
              </td>
            </tr>
          ))}
        </tbody>
      </table></div>

      <h2>Recording</h2>
      <div className="grid2">
        {CATEGORY_GROUPS.map(g => (
          <div className="card" key={g.title}>
            <strong>{g.title}</strong>
            {g.items.map(([key, label]) => (
              <div className="switch" key={key}>
                <span>{label}</span>
                {enabled.get(key)
                  ? <span className="row"><span className="tag good">On</span><button className="quiet" onClick={() => turnOff(key)}>Turn off</button></span>
                  : <span className="tag">Off</span>}
              </div>
            ))}
          </div>
        ))}
      </div>
    </>
  );
}

function SendNow({ userId, device }: { userId: string; device: Row }) {
  const [open, setOpen] = useState(false);
  const actions = device.platform === 'pc' ? PC_ACTIONS : PHONE_ACTIONS.filter(a => !['sms_schedule', 'email_draft', 'call_start'].includes(a));
  const [action, setAction] = useState(actions[0]);
  const [level, setLevel] = useState<Level>('ask_first');
  const [value, setValue] = useState('');
  const [state, setState] = useState<string | null>(null);

  async function send() {
    const params: Row = {};
    if (value.trim()) {
      const key = ['pc_launch', 'app_launch'].includes(action) ? 'app' : action === 'pc_open_url' ? 'url' : action === 'pc_open_file' ? 'file' : 'value';
      params[key] = /^\d+$/.test(value) ? Number(value) : value.trim();
    }
    const { error } = await supabase.from('device_triggers').insert({ user_id: userId, target_device_id: device.id, action, level, params });
    setState(error ? error.message : 'Sent');
    chime(error ? 'soft' : 'done');
  }

  if (!open) return <button className="quiet" onClick={() => setOpen(true)}>Send</button>;
  return (
    <span className="row" style={{ justifyContent: 'flex-end', display: 'inline-flex' }}>
      <select value={action} onChange={e => setAction(e.target.value)}>{actions.map(a => <option key={a} value={a}>{actionLabel(a)}</option>)}</select>
      <input style={{ width: 120 }} placeholder="Value" value={value} onChange={e => setValue(e.target.value)} />
      <select value={level} onChange={e => setLevel(e.target.value as Level)}>{LEVELS.filter(l => l !== 'suggest').map(l => <option key={l} value={l}>{LEVEL_LABEL[l]}</option>)}</select>
      <button onClick={send}>Send</button>
      {state && <span className="muted small">{state}</span>}
    </span>
  );
}
