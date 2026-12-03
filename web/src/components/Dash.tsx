import { useMemo, useState, type ReactNode } from 'react';
import { appName, duration } from '../lib/stats';

/** A headline number: label, value, a chip, and a sparkline that draws itself in. */
export function StatCard({ label, value, chip, spark, filled, delay = 0 }: {
  label: string; value: string; chip?: string; spark?: number[]; filled?: boolean; delay?: number;
}) {
  const path = useMemo(() => {
    if (!spark || spark.length < 2) return null;
    const max = Math.max(1, ...spark), w = 120, h = 56;
    const pts = spark.map((v, i) => [i * w / (spark.length - 1), h - 4 - (v / max) * (h - 12)] as const);
    // Smooth through the points (Catmull-Rom to Bezier).
    let d = `M${pts[0][0]},${pts[0][1]}`;
    for (let i = 0; i < pts.length - 1; i++) {
      const p0 = pts[i - 1] ?? pts[i], p1 = pts[i], p2 = pts[i + 1], p3 = pts[i + 2] ?? p2;
      d += `C${p1[0] + (p2[0] - p0[0]) / 6},${p1[1] + (p2[1] - p0[1]) / 6} ${p2[0] - (p3[0] - p1[0]) / 6},${p2[1] - (p3[1] - p1[1]) / 6} ${p2[0]},${p2[1]}`;
    }
    return { d, area: `${d}L${w},${h}L0,${h}Z`, last: pts[pts.length - 1] };
  }, [spark]);
  return (
    <div className={`stat${filled ? ' filled' : ''}`} style={{ animationDelay: `${delay}s` }}>
      <div className="stat-label">{label}</div>
      <div className="stat-value">{value}</div>
      {chip && <span className="stat-chip">{chip}</span>}
      {path && (
        <svg className="spark" viewBox="0 0 120 56" preserveAspectRatio="none" aria-hidden>
          <defs><linearGradient id={`sg-${label}`} x1="0" y1="0" x2="0" y2="1">
            <stop offset="0" stopColor="currentColor" stopOpacity=".28" /><stop offset="1" stopColor="currentColor" stopOpacity="0" />
          </linearGradient></defs>
          <path d={path.area} fill={`url(#sg-${label})`} className="spark-area" />
          <path d={path.d} fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" pathLength={1} className="spark-line" />
        </svg>
      )}
    </div>
  );
}

/** Minutes active in each hour today: rounded bars that grow in, the current hour in the accent. */
export function HourChart({ hours }: { hours: number[] }) {
  const [hot, setHot] = useState(-1);
  const max = Math.max(60, Math.ceil(Math.max(...hours) / 15) * 15);
  const now = new Date().getHours();
  return (
    <div className="dcard">
      <h3>Active time</h3>
      <div className="hours">
        <div className="y"><span>{max}m</span><span>{Math.round(max / 2)}m</span><span>0m</span></div>
        <div className="bars" onMouseLeave={() => setHot(-1)}>
          {hours.map((m, h) => (
            <div key={h} className="slot" onMouseEnter={() => setHot(h)}>
              <div className="track"><div className={`bar${h === now || h === hot ? ' on' : h > now ? ' later' : ''}`}
                style={{ height: `${(m / max) * 100}%`, animationDelay: `${h * 0.025}s` }} /></div>
              {hot === h && <div className="tip">{String(h).padStart(2, '0')}:00 · {duration(m)}</div>}
              {(h % 6 === 0 || h === 23) && <span className="x">{String(h).padStart(2, '0')}</span>}
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}

/** The most-used apps today: an initial tile, the name, the time, and a bar that fills in. */
export function TopApps({ apps }: { apps: { app: string; minutes: number }[] }) {
  const rows = apps.slice(0, 5);
  const max = Math.max(1, ...rows.map(r => r.minutes));
  return (
    <div className="dcard">
      <h3>Top apps</h3>
      {rows.length === 0 && <div className="empty">Nothing yet today</div>}
      {rows.map((r, i) => {
        const name = appName(r.app);
        return (
          <div className="app" key={r.app} style={{ animationDelay: `${i * 0.06}s` }}>
            <span className="tile" style={{ opacity: 1 - i * 0.12 }}>{name[0]}</span>
            <div>
              <div className="app-top"><span>{name}</span><span className="muted small">{duration(r.minutes)}</span></div>
              <div className="meter"><i style={{ width: `${Math.max(3, r.minutes / max * 100)}%`, animationDelay: `${0.1 + i * 0.07}s`, opacity: 1 - i * 0.13 }} /></div>
            </div>
          </div>
        );
      })}
    </div>
  );
}

export function DCard({ title, children, className = '' }: { title: string; children: ReactNode; className?: string }) {
  return <div className={`dcard ${className}`}><h3>{title}</h3>{children}</div>;
}
