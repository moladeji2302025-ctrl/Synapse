import { useEffect, useRef } from 'react';
// @ts-ignore plain JS module shared with the preview page
import { createFace } from './face.js';

export type Mood = 'idle' | 'greeting' | 'listening' | 'thinking' | 'speaking' | 'happy'
  | 'suggesting' | 'concerned' | 'syncing' | 'sleeping' | 'private';

/** The animated face. Its mood follows what the dashboard is doing. */
export function Face({ mood, level = 0, size = 160, play }: { mood: Mood; level?: number; size?: number; play?: string }) {
  const el = useRef<HTMLDivElement>(null);
  const face = useRef<any>(null);

  useEffect(() => {
    face.current = createFace(el.current, { mood });
    return () => face.current?.destroy();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  useEffect(() => { if (face.current && face.current.mood !== mood) face.current.setMood(mood); }, [mood]);
  useEffect(() => { face.current?.setLevel(level); }, [level]);
  useEffect(() => { if (play) face.current?.play(play); }, [play]);

  return <div ref={el} style={{ width: size, height: size, flex: 'none' }} aria-hidden />;
}
