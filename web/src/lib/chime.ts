// Soft chimes, synthesised (no audio files): sine partials with a quick, gentle attack and a long
// exponential tail, a touch of a fifth above for shimmer. The same four chimes, with the same
// notes, play on Android and on the PC agent, so the system sounds like one thing everywhere.
//
//   chime('prompt')   something needs you: two rising notes (E5 -> A5)
//   chime('done')     something was done: a soft major third together (C6 + E6)
//   chime('soft')     cancelled, declined, undone: two falling notes (A5 -> E5), quieter
//   chime('tap')      a light touch for selections: one short high note (A6), very quiet
//
// Off when the user turns sound off (localStorage 'sound' = 'off').

export type Chime = 'prompt' | 'done' | 'soft' | 'tap';

const NOTES: Record<Chime, { f: number; at: number; dur: number; gain: number }[]> = {
  prompt: [{ f: 659.25, at: 0, dur: 0.9, gain: 0.16 }, { f: 880.0, at: 0.12, dur: 1.1, gain: 0.14 }],
  done: [{ f: 1046.5, at: 0, dur: 1.2, gain: 0.12 }, { f: 1318.5, at: 0.02, dur: 1.2, gain: 0.09 }],
  soft: [{ f: 880.0, at: 0, dur: 0.7, gain: 0.08 }, { f: 659.25, at: 0.14, dur: 0.9, gain: 0.07 }],
  tap: [{ f: 1760.0, at: 0, dur: 0.18, gain: 0.035 }],
};

let ctx: AudioContext | null = null;

export const soundOn = () => localStorage.getItem('sound') !== 'off';
export const setSound = (on: boolean) => localStorage.setItem('sound', on ? 'on' : 'off');

export function chime(kind: Chime) {
  if (!soundOn()) return;
  try {
    ctx ??= new AudioContext();
    if (ctx.state === 'suspended') ctx.resume();
    const now = ctx.currentTime + 0.01;
    const out = ctx.createGain();
    out.gain.value = 1;
    out.connect(ctx.destination);
    for (const n of NOTES[kind]) {
      for (const [mult, share] of [[1, 1], [1.5, 0.12], [2, 0.06]] as const) {
        const osc = ctx.createOscillator();
        const g = ctx.createGain();
        osc.type = 'sine';
        osc.frequency.value = n.f * mult;
        const t = now + n.at;
        g.gain.setValueAtTime(0.0001, t);
        g.gain.exponentialRampToValueAtTime(n.gain * share, t + 0.012); // soft attack
        g.gain.exponentialRampToValueAtTime(0.0001, t + n.dur);       // long tail
        osc.connect(g).connect(out);
        osc.start(t);
        osc.stop(t + n.dur + 0.05);
      }
    }
  } catch {
    // No audio device or autoplay not yet allowed: silence is fine.
  }
}
