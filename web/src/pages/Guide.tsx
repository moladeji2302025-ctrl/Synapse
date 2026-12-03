import { useEffect, useRef, useState } from 'react';
import { chime } from '../lib/chime';
import { callFunction } from '../lib/supabase';
import { useRows } from '../lib/data';
import { dateTime } from '../lib/labels';
import { Face, type Mood } from '../face/FaceView';

/** The guide chat, and the briefs. */
export function Guide(_: { userId: string }) {
  const messages = useRows('guide_messages', q => q.order('created_at').limit(200), [], true);
  const briefs = useRows('briefs', q => q.order('created_at', { ascending: false }).limit(10), [], true);
  const [text, setText] = useState('');
  const [mood, setMood] = useState<Mood>('idle');
  const [level, setLevel] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const end = useRef<HTMLDivElement>(null);

  useEffect(() => { end.current?.scrollIntoView({ block: 'end' }); }, [messages.rows.length]);

  // While the reply is shown, the face speaks for a moment in proportion to its length.
  function speak(reply: string) {
    setMood('speaking');
    const started = performance.now();
    const ms = Math.min(6000, 600 + reply.length * 25);
    const tick = (t: number) => {
      const e = t - started;
      if (e > ms) { setLevel(0); setMood('idle'); return; }
      setLevel(Math.max(0, Math.sin(e / 90) * Math.sin(e / 370) + 0.25 * Math.sin(e / 53)));
      requestAnimationFrame(tick);
    };
    requestAnimationFrame(tick);
  }

  async function send() {
    const message = text.trim();
    if (!message) return;
    setText('');
    setError(null);
    setMood('thinking');
    chime('tap');
    try {
      const { reply } = await callFunction<{ reply: string }>('guide', { message });
      await messages.reload();
      chime('done');
      speak(reply);
    } catch (e: any) {
      setError(e.message ?? String(e));
      setMood('concerned');
      chime('soft');
    }
  }

  async function brief(kind: 'morning' | 'evening') {
    setMood('thinking');
    try { await callFunction('brief', { kind }); await briefs.reload(); setMood('happy'); }
    catch (e: any) { setError(e.message ?? String(e)); setMood('concerned'); }
  }

  return (
    <>
      <div className="hero">
        <Face mood={text && mood === 'idle' ? 'listening' : mood} level={text && mood === 'idle' ? Math.min(1, text.length / 80) : level} size={130} />
        <h1>Guide</h1>
      </div>
      <div className="chat">
        {messages.rows.map(m => <div key={m.id} className={`msg ${m.role}`}>{m.content}</div>)}
        <div ref={end} />
      </div>
      {error && <div className="error">{error}</div>}
      <form className="row" onSubmit={e => { e.preventDefault(); send(); }}>
        <textarea rows={2} className="grow" value={text} onChange={e => setText(e.target.value)}
          onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); send(); } }} />
        <button disabled={mood === 'thinking' || !text.trim()}>Send</button>
      </form>

      <div className="row" style={{ marginTop: 28 }}>
        <h2 className="grow" style={{ margin: 0 }}>Briefs</h2>
        <button className="quiet" onClick={() => brief('morning')}>Morning</button>
        <button className="quiet" onClick={() => brief('evening')}>Evening</button>
      </div>
      {briefs.rows.map(b => (
        <div key={b.id} className="card" style={{ marginTop: 10 }}>
          <div className="muted small">{b.kind === 'morning' ? 'Morning' : 'Evening'} · {dateTime(b.created_at)}</div>
          <p style={{ whiteSpace: 'pre-wrap', marginBottom: 0 }}>{b.content}</p>
        </div>
      ))}
    </>
  );
}
