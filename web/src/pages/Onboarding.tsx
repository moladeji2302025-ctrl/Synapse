import { useEffect, useMemo, useState } from 'react';
import type { User } from '@supabase/supabase-js';
import { chime } from '../lib/chime';
import { callFunction, supabase } from '../lib/supabase';
import { demo } from '../lib/demo';
import { Face, type Mood } from '../face/FaceView';
import { GoogleMark } from '../Icons';

/*
 * First sign-in: five short steps that give the system its starting picture of the user.
 *   1. what they want help with      -> profiles.needs
 *   2. about them                    -> profiles name, university, course, year
 *   3. their day                     -> profiles wake/sleep, user_settings brief times
 *   4. their timetable               -> a document read into timetable_entries, a calendar feed,
 *                                       or Google Calendar (each its own explicit act of consent)
 *   5. their devices                 -> profiles.devices
 * Progress is saved at each step and the step is remembered on this browser, so leaving for
 * Google Calendar's consent page (or closing the tab) resumes where the user was. Recording
 * categories are not switched on here: that happens on the phone or PC that records.
 */

const STEPS = ['Help', 'About you', 'Your day', 'Timetable', 'Devices'] as const;

type Draft = {
  needs: string[]; first_name: string; last_name: string; university: string; course: string; year_of_study: string;
  wake_time: string; sleep_time: string; devices: string[]; morning_brief: string; evening_brief: string;
};

// Small line icons on a 24px grid, one per choice.
const ICON: Record<string, string> = {
  planning: 'M4 6h16v14H4zM4 10h16M9 3v4M15 3v4M8 14h3',
  timekeeping: 'M12 21a8 8 0 1 0 0-16 8 8 0 0 0 0 16zM12 9v4l2.5 2M9 2h6',
  remembering: 'M6 3h12v18l-6-4-6 4z',
  starting: 'M6 4l13 8-13 8z',
  focus: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM12 12h.01',
  other: 'M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8zM19 16l.8 2.2L22 19l-2.2.8L19 22l-.8-2.2L16 19l2.2-.8z',
  upload: 'M12 16V4M7 9l5-5 5 5M4 16v4h16v-4',
  feed: 'M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0-5.7-5.7l-1 1M14 10a4 4 0 0 0-5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1',
  later: 'M5 12h14M13 6l6 6-6 6',
  android: 'M7 2h10a1 1 0 0 1 1 1v18a1 1 0 0 1-1 1H7a1 1 0 0 1-1-1V3a1 1 0 0 1 1-1zM11 18h2',
  pc: 'M3 5h18v11H3zM8 20h8M12 16v4',
  web: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18',
  back: 'M15 6l-6 6 6 6',
};
const TINT: Record<string, string> = {
  planning: '#6d6fe0', timekeeping: '#d08a3a', remembering: '#c0569a', starting: '#2f9e6e', focus: '#4f7fd8', other: '#d0603f',
  upload: '#6d6fe0', feed: '#2f9e6e', later: '#8d91a7', android: '#2f9e6e', pc: '#4f7fd8', web: '#6d6fe0',
};

function Glyph({ name }: { name: string }) {
  return (
    <svg viewBox="0 0 24 24" width="20" height="20" fill="none" stroke={TINT[name] ?? 'currentColor'} strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d={ICON[name]} />
    </svg>
  );
}

function Choice({ id, label, on, toggle }: { id: string; label: string; on: boolean; toggle: () => void }) {
  return (
    <button type="button" className="choice" aria-pressed={on} onClick={() => { chime('tap'); toggle(); }}>
      {id === 'google' ? <GoogleMark /> : <Glyph name={id} />}
      <span>{label}</span>
    </button>
  );
}

const NEEDS: [string, string][] = [
  ['planning', 'Planning my day'], ['timekeeping', 'Keeping time'], ['remembering', 'Remembering things'],
  ['starting', 'Getting started'], ['focus', 'Staying focused'], ['other', 'Something else'],
];
const TIMETABLE: [string, string][] = [['upload', 'Upload a file'], ['feed', 'Calendar link'], ['google', 'Google Calendar'], ['later', 'Later']];
const DEVICES: [string, string][] = [['android', 'Android phone'], ['pc', 'Windows PC'], ['web', 'Only this browser']];
const YEARS: [string, string][] = [['1', '1st year'], ['2', '2nd year'], ['3', '3rd year'], ['4', '4th year'], ['5', '5th year'], ['6', '6th year'], ['postgrad', 'Postgraduate'], ['other', 'Other']];

const hm = (t: string | null | undefined, fallback: string) => (t ? t.slice(0, 5) : fallback);

export function Onboarding({ user, onDone }: { user: User; onDone: () => void }) {
  const userId = user.id;
  const stepKey = `onboarding-step:${userId}`;
  const [step, setStep] = useState(() => Math.min(Number(localStorage.getItem(stepKey) ?? 0) || 0, STEPS.length - 1));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [timetable, setTimetable] = useState<string | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [feedUrl, setFeedUrl] = useState('');
  const meta = (user.user_metadata ?? {}) as Record<string, string | undefined>;
  const [d, setD] = useState<Draft>(() => ({
    needs: [], first_name: meta.given_name ?? meta.full_name?.split(' ')[0] ?? meta.name?.split(' ')[0] ?? '',
    last_name: meta.family_name ?? meta.full_name?.split(' ').slice(1).join(' ') ?? '', university: '', course: '', year_of_study: '',
    wake_time: '07:00', sleep_time: '23:00', devices: [], morning_brief: '07:00', evening_brief: '21:00',
  }));
  const set = (patch: Partial<Draft>) => setD(x => ({ ...x, ...patch }));
  const toggleIn = (key: 'needs' | 'devices', v: string) => setD(x => ({ ...x, [key]: x[key].includes(v) ? x[key].filter(y => y !== v) : [...x[key], v] }));

  // Resume: whatever was saved before (an earlier visit, or before Google Calendar's page).
  useEffect(() => {
    if (demo) return;
    Promise.all([
      supabase.from('profiles').select('*').eq('user_id', userId).maybeSingle(),
      supabase.from('user_settings').select('morning_brief,evening_brief').eq('user_id', userId).maybeSingle(),
    ]).then(([p, s]) => {
      const r = p.data, u = s.data;
      setD(x => ({
        ...x,
        ...(r ? {
          needs: r.needs ?? [], first_name: r.first_name ?? x.first_name, last_name: r.last_name ?? x.last_name,
          university: r.university ?? '', course: r.course ?? '', year_of_study: r.year_of_study ?? '',
          wake_time: hm(r.wake_time, x.wake_time), sleep_time: hm(r.sleep_time, x.sleep_time), devices: r.devices ?? [],
        } : {}),
        ...(u ? { morning_brief: hm(u.morning_brief, x.morning_brief), evening_brief: hm(u.evening_brief, x.evening_brief) } : {}),
      }));
    });
  }, [userId]);

  useEffect(() => { localStorage.setItem(stepKey, String(step)); }, [step, stepKey]);

  async function saveProfile(extra: Record<string, unknown> = {}) {
    if (demo) return;
    const { error } = await supabase.from('profiles').upsert({
      user_id: userId, needs: d.needs, first_name: d.first_name.trim() || null, last_name: d.last_name.trim() || null,
      university: d.university.trim() || null, course: d.course.trim() || null, year_of_study: d.year_of_study || null,
      wake_time: d.wake_time || null, sleep_time: d.sleep_time || null, devices: d.devices,
      updated_at: new Date().toISOString(), ...extra,
    });
    if (error) throw new Error(error.message);
  }

  // What each step needs before Continue.
  const ready = useMemo(() => [
    d.needs.length > 0,
    d.first_name.trim().length > 0,
    Boolean(d.wake_time && d.sleep_time && d.morning_brief && d.evening_brief),
    timetable === 'later' || timetable === 'google' || (timetable === 'upload' && !!file) || (timetable === 'feed' && /^(https|webcal):\/\//i.test(feedUrl.trim())),
    d.devices.length > 0,
  ][step], [d, step, timetable, file, feedUrl]);

  async function timetableAction() {
    if (timetable === 'upload' && file) {
      const id = crypto.randomUUID();
      const path = `${userId}/${id}/${file.name.replace(/[^\w.\- ]/g, '_')}`;
      const up = await supabase.storage.from('documents').upload(path, file, { contentType: file.type });
      if (up.error) throw new Error(up.error.message);
      const ins = await supabase.from('documents').insert({ id, user_id: userId, name: file.name, kind: 'timetable', storage_path: path, mime: file.type, size_bytes: file.size });
      if (ins.error) throw new Error(ins.error.message);
      // Reading can take a while or fail; the file stays in Documents either way.
      await callFunction('read-document', { document_id: id }).catch(() => {});
    } else if (timetable === 'feed') {
      const out = await callFunction<{ error?: string }>('connector-link', { provider: 'ics_feed', url: feedUrl.trim() });
      if (out?.error) throw new Error(out.error);
    } else if (timetable === 'google') {
      localStorage.setItem(stepKey, String(step + 1));
      const { url } = await callFunction<{ url: string }>('google-connect', { return_to: location.origin + location.pathname });
      location.href = url;
      return false;
    }
    return true;
  }

  async function next() {
    if (!ready || busy) return;
    setBusy(true);
    setError(null);
    try {
      if (!demo) {
        if (step === 2) {
          await supabase.from('user_settings').upsert({
            user_id: userId, timezone: Intl.DateTimeFormat().resolvedOptions().timeZone,
            morning_brief: d.morning_brief, evening_brief: d.evening_brief, updated_at: new Date().toISOString(),
          });
        }
        if (step === 3 && !(await timetableAction())) return;
      }
      if (step === STEPS.length - 1) {
        await saveProfile({ onboarded_at: new Date().toISOString() });
        localStorage.removeItem(stepKey);
        chime('done');
        onDone();
        return;
      }
      await saveProfile();
      chime('tap');
      setStep(step + 1);
    } catch (e: any) {
      setError(e.message ?? String(e));
      chime('soft');
    } finally {
      setBusy(false);
    }
  }

  const back = () => { if (step > 0) { chime('tap'); setError(null); setStep(step - 1); } };
  const mood: Mood = error ? 'concerned' : busy ? 'thinking' : step === 0 ? 'greeting' : 'listening';

  return (
    <div className="onb">
      <aside className="onb-side">
        <div className="brand"><span className="mark">S</span>Synapse</div>
        <div className="orbits" aria-hidden>
          <svg viewBox="0 0 400 400" className="rings">
            {[80, 130, 180].map(r => <circle key={r} cx="200" cy="200" r={r} fill="none" stroke="#d9d9ea" strokeDasharray="2 6" strokeLinecap="round" />)}
          </svg>
          {(['planning', 'timekeeping', 'remembering', 'android', 'pc', 'focus'] as const).map((n, i) => (
            <span key={n} className={`orbit o${i % 3}`} style={{ ['--a' as string]: `${i * 60 + (i % 2) * 25}deg` }}>
              <span className="satellite"><Glyph name={n} /></span>
            </span>
          ))}
          <div className="onb-face"><Face mood={mood} size={110} /></div>
        </div>
        <ol className="onb-steps">
          {STEPS.map((s, i) => <li key={s} className={i === step ? 'now' : i < step ? 'done' : ''}>{s}</li>)}
        </ol>
      </aside>

      <section className="onb-main">
        <div className="onb-dots" aria-hidden>{STEPS.map((s, i) => <span key={s} className={i <= step ? 'on' : ''} />)}</div>
        <form key={step} className="onb-step" onSubmit={e => { e.preventDefault(); next(); }}>
          <span className="onb-logo"><span className="mark">S</span></span>

          {step === 0 && <>
            <h1>What do you need help with?</h1>
            <div className="choices">{NEEDS.map(([id, label]) => <Choice key={id} id={id} label={label} on={d.needs.includes(id)} toggle={() => toggleIn('needs', id)} />)}</div>
          </>}

          {step === 1 && <>
            <h1>About you</h1>
            <div className="fields two">
              <label>First name<input value={d.first_name} onChange={e => set({ first_name: e.target.value })} placeholder="First name" autoComplete="given-name" maxLength={80} autoFocus /></label>
              <label>Last name<input value={d.last_name} onChange={e => set({ last_name: e.target.value })} placeholder="Last name" autoComplete="family-name" maxLength={80} /></label>
            </div>
            <div className="fields">
              <label>University<input value={d.university} onChange={e => set({ university: e.target.value })} placeholder="University" autoComplete="organization" maxLength={120} /></label>
            </div>
            <div className="fields two">
              <label>Course<input value={d.course} onChange={e => set({ course: e.target.value })} placeholder="Course" maxLength={120} /></label>
              <label>Year<select value={d.year_of_study} onChange={e => set({ year_of_study: e.target.value })}>
                <option value="">Year</option>{YEARS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
              </select></label>
            </div>
          </>}

          {step === 2 && <>
            <h1>Your day</h1>
            <div className="fields two">
              <label>Wake up<input type="time" value={d.wake_time} onChange={e => set({ wake_time: e.target.value })} required /></label>
              <label>Sleep<input type="time" value={d.sleep_time} onChange={e => set({ sleep_time: e.target.value })} required /></label>
            </div>
            <div className="fields two">
              <label>Morning brief<input type="time" step={3600} value={d.morning_brief} onChange={e => set({ morning_brief: e.target.value })} required /></label>
              <label>Evening report<input type="time" step={3600} value={d.evening_brief} onChange={e => set({ evening_brief: e.target.value })} required /></label>
            </div>
          </>}

          {step === 3 && <>
            <h1>Your timetable</h1>
            <div className="choices">{TIMETABLE.map(([id, label]) => <Choice key={id} id={id} label={label} on={timetable === id} toggle={() => setTimetable(id)} />)}</div>
            {timetable === 'upload' && <div className="fields reveal"><label>File<input type="file" accept=".pdf,image/*,.txt,.csv" onChange={e => setFile(e.target.files?.[0] ?? null)} /></label></div>}
            {timetable === 'feed' && <div className="fields reveal"><label>Link<input value={feedUrl} onChange={e => setFeedUrl(e.target.value)} placeholder="https:// or webcal://" autoFocus /></label></div>}
          </>}

          {step === 4 && <>
            <h1>Your devices</h1>
            <div className="choices">{DEVICES.map(([id, label]) => <Choice key={id} id={id} label={label} on={d.devices.includes(id)} toggle={() => toggleIn('devices', id)} />)}</div>
          </>}

          {error && <div className="error">{error}</div>}
          <div className="onb-actions">
            {step > 0 ? <button type="button" className="quiet" onClick={back} disabled={busy}><svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" strokeLinejoin="round" aria-hidden><path d={ICON.back} /></svg>Go back</button> : <span />}
            <button disabled={!ready || busy}>{busy ? '…' : step === STEPS.length - 1 ? 'Finish' : 'Continue'}</button>
          </div>
        </form>
      </section>
    </div>
  );
}
