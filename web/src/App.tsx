import { useEffect, useLayoutEffect, useRef, useState } from 'react';
import { chime } from './lib/chime';
import type { Session } from '@supabase/supabase-js';
import { configured, supabase } from './lib/supabase';
import { Face } from './face/FaceView';
import { Today } from './pages/Today';
import { Tasks } from './pages/Tasks';
import { Activity } from './pages/Activity';
import { Devices } from './pages/Devices';
import { Guide } from './pages/Guide';
import { Documents } from './pages/Documents';
import { Account } from './pages/Account';
import { Onboarding } from './pages/Onboarding';
import { GoogleMark, Icon } from './Icons';
import { demo } from './lib/demo';
import { useWebPresence } from './lib/presence';

const PAGES = [
  ['today', 'Today', Today],
  ['tasks', 'Tasks', Tasks],
  ['activity', 'Activity', Activity],
  ['devices', 'Devices', Devices],
  ['guide', 'Guide', Guide],
  ['documents', 'Documents', Documents],
  ['account', 'Account', Account],
] as const;
type PageId = (typeof PAGES)[number][0];

function usePage(): [PageId, (p: PageId) => void] {
  const read = () => (PAGES.find(p => p[0] === location.hash.slice(1))?.[0] ?? 'today') as PageId;
  const [page, setPage] = useState<PageId>(read);
  useEffect(() => {
    const on = () => setPage(read());
    addEventListener('hashchange', on);
    return () => removeEventListener('hashchange', on);
  }, []);
  return [page, p => { if (p !== page) chime('tap'); location.hash = p; }];
}

export function App() {
  const [session, setSession] = useState<Session | null | undefined>(undefined);
  const [page, go] = usePage();

  useEffect(() => {
    if (demo) { setSession({ user: { id: 'demo' } } as Session); return; }
    supabase.auth.getSession().then(({ data }) => setSession(data.session));
    const { data } = supabase.auth.onAuthStateChange((_e, s) => setSession(s));
    return () => data.subscription.unsubscribe();
  }, []);

  // The briefs and the guide read "today" in the user's own time zone.
  const userId = session?.user.id;
  useEffect(() => {
    if (!userId || demo) return;
    const timezone = Intl.DateTimeFormat().resolvedOptions().timeZone;
    supabase.from('user_settings').select('timezone').eq('user_id', userId).maybeSingle().then(({ data }) => {
      if (data?.timezone !== timezone) supabase.from('user_settings').upsert({ user_id: userId, timezone, updated_at: new Date().toISOString() }).then(() => {});
    });
  }, [userId]);

  // Onboarding shows until the user finishes it (profiles.onboarded_at). ?demo&onboarding previews it.
  const [onboarded, setOnboarded] = useState<boolean | undefined>(undefined);
  useEffect(() => {
    if (!userId) { setOnboarded(undefined); return; }
    if (demo) { setOnboarded(!new URLSearchParams(location.search).has('onboarding')); return; }
    supabase.from('profiles').select('onboarded_at').eq('user_id', userId).maybeSingle()
      .then(({ data, error }) => setOnboarded(error ? true : Boolean(data?.onboarded_at)));
  }, [userId]);

  if (!configured && !demo) return <Centered><p>Set VITE_SUPABASE_URL and VITE_SUPABASE_ANON_KEY in web/.env.local.</p></Centered>;
  if (session === undefined) return <Centered><Face mood="syncing" /></Centered>;
  if (!session) return <SignIn />;
  if (onboarded === undefined) return <Centered><Face mood="syncing" /></Centered>;
  if (!onboarded) return <Onboarding user={session.user} onDone={() => { setOnboarded(true); go('today'); }} />;

  return <Shell page={page} go={go} userId={session.user.id} />;
}

/** The signed-in layout: the top bar, whose pill slides to the current page, and the page. */
function Shell({ page, go, userId }: { page: PageId; go: (p: PageId) => void; userId: string }) {
  useWebPresence(userId);
  const navRef = useRef<HTMLElement>(null);
  const [slider, setSlider] = useState<React.CSSProperties>({ opacity: 0 });
  useLayoutEffect(() => {
    const place = () => {
      const a = navRef.current?.querySelector<HTMLElement>('a[aria-current="page"]');
      if (a) setSlider({ left: a.offsetLeft, width: a.offsetWidth, opacity: 1 });
    };
    place();
    addEventListener('resize', place);
    return () => removeEventListener('resize', place);
  }, [page]);
  const Page = PAGES.find(p => p[0] === page)![2];
  return (
    <div className="shell">
      <header className="top">
        <div className="brand"><span className="mark">S</span>Synapse</div>
        <nav className="pages" ref={navRef}>
          <span className="slider" style={slider} />
          {PAGES.map(([id, label]) => (
            <a key={id} href={`#${id}`} aria-current={id === page ? 'page' : undefined} onClick={() => go(id)}>
              <Icon name={id} /><span>{label}</span>
            </a>
          ))}
        </nav>
        <span />
      </header>
      <main key={page} className="enter"><Page userId={userId} /></main>
    </div>
  );
}

function Centered({ children }: { children: React.ReactNode }) {
  return <div className="centered">{children}</div>;
}

function SignIn() {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(create: boolean) {
    setBusy(true);
    setError(null);
    const { error } = create
      ? await supabase.auth.signUp({ email, password })
      : await supabase.auth.signInWithPassword({ email, password });
    if (error) setError(error.message);
    setBusy(false);
  }

  // Supabase Auth's Google provider: the browser goes to Google and comes back here signed in
  // (supabase-js reads the session from the return URL). This page's URL must be on the
  // project's Redirect URLs list.
  async function google() {
    setBusy(true);
    setError(null);
    // Ask Auth first, so a project without Google switched on gives a plain message here instead
    // of a raw error page from the provider redirect.
    const url = import.meta.env.VITE_SUPABASE_URL as string, key = import.meta.env.VITE_SUPABASE_ANON_KEY as string;
    const enabled = await fetch(`${url}/auth/v1/settings`, { headers: { apikey: key } })
      .then(r => r.json()).then(s => Boolean(s?.external?.google)).catch(() => true);
    if (!enabled) { setError("Google sign-in isn't turned on yet"); setBusy(false); return; }
    const { error } = await supabase.auth.signInWithOAuth({ provider: 'google', options: { redirectTo: location.origin + location.pathname } });
    if (error) { setError(error.message); setBusy(false); }
  }

  return (
    <div className="signin-split">
      <div className="signin-face">
        <Face mood={error ? 'concerned' : busy ? 'thinking' : 'greeting'} size={340} />
        <div className="word">Synapse</div>
      </div>
      <form className="signin-form" onSubmit={e => { e.preventDefault(); submit(false); }}>
        <h1>Welcome</h1>
        <button type="button" className="quiet google" disabled={busy} onClick={google}><GoogleMark /> Continue with Google</button>
        <div className="or"><span>or</span></div>
        <input type="email" placeholder="Email" autoComplete="username" value={email} onChange={e => setEmail(e.target.value)} required />
        <input type="password" placeholder="Password" autoComplete="current-password" value={password} onChange={e => setPassword(e.target.value)} required />
        {error && <div className="error">{error}</div>}
        <button disabled={busy}>Sign in</button>
        <button type="button" className="link" disabled={busy} onClick={() => submit(true)}>Create account</button>
      </form>
    </div>
  );
}
