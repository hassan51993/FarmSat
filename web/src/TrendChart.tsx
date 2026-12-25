import { useState } from 'react';
import type { HealthAlert, TrendPoint } from './types';

type Labels = { median: string; band: string; low: string; date: string; table: string; classes: Record<'bare' | 'weak' | 'moderate' | 'healthy', string> };

const W = 340, H = 190, L = 34, R = 52, T = 14, B = 26;
const Y = (v: number) => T + (1 - Math.max(0, Math.min(1, v))) * (H - T - B);
// The health class edges from the report (bare < 0.15 < weak < 0.30 < moderate < 0.50 < healthy).
const EDGES: { v: number; key: keyof Labels['classes'] }[] = [
  { v: 0.15, key: 'weak' },
  { v: 0.3, key: 'moderate' },
  { v: 0.5, key: 'healthy' },
];

/** Median NDVI per clear image, with the middle 80% of the field as a band. One series, so no legend. */
export default function TrendChart({ points, alerts, labels }: { points: TrendPoint[]; alerts: HealthAlert[]; labels: Labels }) {
  const [hover, setHover] = useState<number | null>(null);
  if (points.length === 0) return null;

  const t = points.map((p) => Date.parse(p.date));
  const t0 = t[0], t1 = t[t.length - 1];
  const X = (ms: number) => (t1 === t0 ? (L + W - R) / 2 : L + ((ms - t0) / (t1 - t0)) * (W - L - R));
  const xs = t.map(X);
  const line = points.map((p, i) => `${i ? 'L' : 'M'}${xs[i].toFixed(1)},${Y(p.ndviMedian).toFixed(1)}`).join('');
  const band =
    points.map((p, i) => `${i ? 'L' : 'M'}${xs[i].toFixed(1)},${Y(p.ndviP90).toFixed(1)}`).join('') +
    points.map((_, j) => { const i = points.length - 1 - j; return `L${xs[i].toFixed(1)},${Y(points[i].ndviP10).toFixed(1)}`; }).join('') + 'Z';
  const alertDates = new Set(alerts.filter((a) => a.severity !== 'info').map((a) => a.date));
  const months = monthTicks(t0, t1);
  const h = hover === null ? null : points[hover];

  return (
    <div className="trend" data-testid="trend-chart" dir="ltr">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={labels.median} onMouseLeave={() => setHover(null)}>
        {EDGES.map((e) => (
          <g key={e.v}>
            <line x1={L} x2={W - R} y1={Y(e.v)} y2={Y(e.v)} className="grid" />
            <text x={L - 4} y={Y(e.v) + 3} className="axis" textAnchor="end">{e.v.toFixed(2)}</text>
          </g>
        ))}
        <text x={L} y={T - 4} className="axis">NDVI</text>
        {/* Class names sit in the right margin, outside the plot, so they never cover the line. */}
        <text x={W - R + 6} y={(Y(1) + Y(0.5)) / 2 + 3} className="axis">{labels.classes.healthy}</text>
        <text x={W - R + 6} y={(Y(0.5) + Y(0.3)) / 2 + 3} className="axis">{labels.classes.moderate}</text>
        <text x={W - R + 6} y={(Y(0.3) + Y(0.15)) / 2 + 3} className="axis">{labels.classes.weak}</text>
        <text x={W - R + 6} y={(Y(0.15) + Y(0)) / 2 + 3} className="axis">{labels.classes.bare}</text>
        <line x1={L} x2={W - R} y1={Y(0)} y2={Y(0)} className="baseline" />
        {months.map((m) => (
          <text key={m.ms} x={X(m.ms)} y={H - 8} className="axis" textAnchor="middle">{m.label}</text>
        ))}
        <path d={band} className="band" />
        <path d={line} className="line" />
        {hover !== null && <line x1={xs[hover]} x2={xs[hover]} y1={T} y2={Y(0)} className="crosshair" />}
        {points.map((p, i) => (
          <circle key={p.date} cx={xs[i]} cy={Y(p.ndviMedian)} r={alertDates.has(p.date) ? 5.5 : 4}
            className={alertDates.has(p.date) ? 'dot alert' : 'dot'} data-testid={alertDates.has(p.date) ? 'trend-alert-dot' : undefined} />
        ))}
        {points.map((p, i) => {
          const left = i === 0 ? L : (xs[i - 1] + xs[i]) / 2;
          const right = i === points.length - 1 ? W - R : (xs[i] + xs[i + 1]) / 2;
          return <rect key={p.date} x={left} y={T} width={Math.max(1, right - left)} height={H - T - B} fill="transparent"
            onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} tabIndex={0} />;
        })}
      </svg>
      {h && (
        <div className="tip" data-testid="trend-tip" style={{ left: `${(xs[hover!] / W) * 100}%` }}>
          <b>{h.date}</b>
          <span>{labels.median}: {h.ndviMedian.toFixed(2)}</span>
          <span>{labels.band}: {h.ndviP10.toFixed(2)}–{h.ndviP90.toFixed(2)}</span>
          <span>{labels.low}: {Math.round(h.lowShare * 100)}%</span>
        </div>
      )}
      <details>
        <summary>{labels.table}</summary>
        <table data-testid="trend-table">
          <thead><tr><th>{labels.date}</th><th>{labels.median}</th><th>{labels.low}</th></tr></thead>
          <tbody>
            {points.map((p) => (
              <tr key={p.date}><td>{p.date}</td><td>{p.ndviMedian.toFixed(2)}</td><td>{Math.round(p.lowShare * 100)}%</td></tr>
            ))}
          </tbody>
        </table>
      </details>
    </div>
  );
}

function monthTicks(t0: number, t1: number): { ms: number; label: string }[] {
  const out: { ms: number; label: string }[] = [];
  const d = new Date(t0);
  d.setUTCDate(1);
  d.setUTCMonth(d.getUTCMonth() + 1);
  const step = (t1 - t0) / 86_400_000 > 200 ? 2 : 1;
  for (; d.getTime() <= t1; d.setUTCMonth(d.getUTCMonth() + step)) {
    out.push({ ms: d.getTime(), label: d.toLocaleDateString('en', { month: 'short', timeZone: 'UTC' }) });
  }
  return out;
}
