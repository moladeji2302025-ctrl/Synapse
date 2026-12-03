import { useMemo } from 'react';

export type TerrainBlock = { start: string; end: string; source: string; confidence?: number | null };

const FROM_HOUR = 6;
const SAMPLES = 120;

/** Heights along the day (6:00 to 24:00), as on the phone: busy blocks are smooth hills, open time 0. */
export function terrainHeights(blocks: TerrainBlock[], dayStart: Date): number[] {
  const from = dayStart.getTime() + FROM_HOUR * 3_600_000;
  const span = (24 - FROM_HOUR) * 3_600_000;
  const h = new Array<number>(SAMPLES).fill(0);
  for (const b of blocks) {
    const s = Date.parse(b.start), e = Date.parse(b.end);
    if (!(e > s)) continue;
    const weight = b.source === 'routine' ? Math.min(0.95, 0.45 + 0.5 * (b.confidence ?? 0.6)) : 1;
    for (let i = 0; i < SAMPLES; i++) {
      const t = from + (span * i) / (SAMPLES - 1);
      if (t < s || t > e) continue;
      const x = (t - s) / (e - s);
      h[i] = Math.max(h[i], weight * (0.35 + 0.65 * (0.5 - 0.5 * Math.cos(2 * Math.PI * x))));
    }
  }
  return h;
}

/**
 * The day drawn as terrain (PROJECT_CONTEXT §8a): busy stretches rise as hills, open time is flat
 * water. The hills rise in when shown, the water drifts slowly, a dot marks now.
 */
export function Terrain({ blocks }: { blocks: TerrainBlock[] }) {
  const W = 600, H = 90, base = 70, top = 8;
  const dayStart = useMemo(() => { const d = new Date(); d.setHours(0, 0, 0, 0); return d; }, []);
  const heights = useMemo(() => terrainHeights(blocks, dayStart), [blocks, dayStart]);
  const hill = `M0,${base} ` + heights.map((v, i) => `L${(i * W) / (SAMPLES - 1)},${base - (base - top) * v}`).join(' ') + ` L${W},${base} Z`;
  const ripple = Array.from({ length: 101 }, (_, i) => `${i ? 'L' : 'M'}${(i * W * 2) / 100},${base + 1.5 * Math.sin((i / 100) * 12 * Math.PI)}`).join(' ');
  const nowFrac = Math.min(1, Math.max(0, (Date.now() - dayStart.getTime() - FROM_HOUR * 3_600_000) / ((24 - FROM_HOUR) * 3_600_000)));
  return (
    <svg className="terrain" viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="none" role="img" aria-label="Today">
      <defs>
        <linearGradient id="hill" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0" stopColor="var(--navy)" />
          <stop offset="1" stopColor="var(--accent-soft)" />
        </linearGradient>
        <clipPath id="day"><rect width={W} height={H} /></clipPath>
      </defs>
      <g clipPath="url(#day)">
        <path className="water" d={ripple} fill="none" stroke="var(--accent-soft)" strokeWidth="2" />
      </g>
      <path className="hills" d={hill} fill="url(#hill)" />
      <circle cx={nowFrac * W} cy={base} r="5" fill="#fff" />
      <circle cx={nowFrac * W} cy={base} r="3" fill="var(--navy)" />
    </svg>
  );
}
