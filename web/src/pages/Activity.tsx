import { useState } from 'react';
import { useDevices, usePlaces, useRows } from '../lib/data';
import { actionLabel, dateTime, LEVEL_LABEL, outcomeLabel, type Level } from '../lib/labels';

const tone = (o: string | null) =>
  o === 'executed' || o === 'accepted' || o === 'manual' ? 'good'
  : o === 'failed' || o === 'expired' ? 'bad'
  : o === 'cancelled' || o === 'rejected' || o === 'undone' ? 'warn' : '';

/** Every logged action, and every cross-device trigger with what the target did. */
export function Activity(_: { userId: string }) {
  const [limit, setLimit] = useState(100);
  const places = usePlaces();
  const devices = useDevices();
  const log = useRows('action_log', q => q.order('at', { ascending: false }).limit(limit), [limit], true);
  const triggers = useRows('device_triggers', q => q.order('created_at', { ascending: false }).limit(50), [], true);
  const name = (id: string | null) => devices.rows.find(d => d.id === id)?.name ?? '';

  return (
    <>
      <h1>Activity</h1>
      <div className="card flush"><table>
        <thead><tr><th>When</th><th>Action</th><th>Level</th><th>Outcome</th><th>Where</th></tr></thead>
        <tbody>
          {log.rows.map(r => (
            <tr key={r.id}>
              <td className="muted">{dateTime(r.at)}</td>
              <td>{actionLabel(r.action)}<div className="muted small">{name(r.device_id)}</div></td>
              <td>{r.level ? LEVEL_LABEL[r.level as Level] : ''}</td>
              <td><span className={`tag ${tone(r.outcome)}`}>{outcomeLabel(r.outcome)}</span></td>
              <td className="muted">{r.place_id ? places.get(r.place_id) : ''}</td>
            </tr>
          ))}
        </tbody>
      </table></div>
      {log.rows.length >= limit && <p><button className="quiet" onClick={() => setLimit(l => l + 200)}>More</button></p>}

      <h2>Between devices</h2>
      <div className="card flush"><table>
        <thead><tr><th>When</th><th>Action</th><th>From</th><th>To</th><th>Outcome</th></tr></thead>
        <tbody>
          {triggers.rows.map(t => (
            <tr key={t.id}>
              <td className="muted">{dateTime(t.created_at)}</td>
              <td>{actionLabel(t.action)}</td>
              <td>{name(t.source_device_id) || 'Web'}</td>
              <td>{name(t.target_device_id)}</td>
              <td><span className={`tag ${tone(t.outcome)}`}>{t.outcome ? outcomeLabel(t.outcome) : t.delivered_at ? 'Delivered' : 'Waiting'}</span></td>
            </tr>
          ))}
        </tbody>
      </table></div>
    </>
  );
}
