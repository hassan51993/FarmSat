import { useState } from 'react';
import type { HealthAlert, TrendPoint } from './types';

export type Metric = 'ndvi' | 'ndmi' | 'water';

type Labels = {
  median: string;
  band: string;
  low: string;
  date: string;
  table: string;
  moisture: string;
  classes: Record<'bare' | 'weak' | 'moderate' | 'healthy', string>;
  wetness: Record<'dry' | 'moist' | 'wet', string>;
  water: string;
  waterBands: Record<'little' | 'much', string>;
};

const W = 340, H = 190, L = 34, R = 52, T = 14, B = 26;

type Scale = {
  min: number;
  max: number;
  edges: number[];
  /** Names for the bands between the edges, from the bottom up, shown in the right margin. */
  bands: string[];
  color: string;
  title: string;
  get: (p: TrendPoint) => { mid: number; lo: number; hi: number } | null;
  /** How an axis or tooltip value reads. */
  fmt: (x: number) => string;
  /** Whether the series has a spread band (the middle 80% of the field). */
  spread: boolean;
};

const two = (x: number) => x.toFixed(2);
const percent = (x: number) => `${Math.round(x * 100)}%`;

function scaleFor(metric: Metric, labels: Labels, points: TrendPoint[]): Scale {
  if (metric === 'water') {
    const top = Math.max(0.2, Math.ceil(Math.max(...points.map((p) => p.waterShare ?? 0)) * 1.25 * 10) / 10);
    return {
      min: 0, max: top, edges: [0.05], color: '#2166ac', title: labels.water, fmt: percent, spread: false,
      bands: [labels.waterBands.little, labels.waterBands.much],
      get: (p) => (p.waterShare == null ? null : { mid: p.waterShare, lo: p.waterShare, hi: p.waterShare }),
    };
  }
  return metric === 'ndvi'
    ? {
        fmt: two, spread: true,
        // The health class edges from the report (bare < 0.15 < weak < 0.30 < moderate < 0.50 < healthy).
        min: 0, max: 1, edges: [0.15, 0.3, 0.5], color: 'var(--green)', title: 'NDVI',
        bands: [labels.classes.bare, labels.classes.weak, labels.classes.moderate, labels.classes.healthy],
        get: (p) => ({ mid: p.ndviMedian, lo: p.ndviP10, hi: p.ndviP90 }),
      }
    : {
        min: -0.4, max: 0.6, edges: [0, 0.2], color: '#01665e', title: 'NDMI', fmt: two, spread: true,
        bands: [labels.wetness.dry, labels.wetness.moist, labels.wetness.wet],
        get: (p) => (p.ndmiMedian == null ? null : { mid: p.ndmiMedian, lo: p.ndmiP10 ?? p.ndmiMedian, hi: p.ndmiP90 ?? p.ndmiMedian }),
      };
}

/** One index per clear image: the median, with the middle 80% of the field as a band. One series, so no legend. */
export type Expected = { date: string; low: number; high: number };

/** With `expected` (NDVI only): dashed lines for the rough normal range of the user's crop at each date, and a legend. */
export default function TrendChart({ points: all, alerts, labels, metric = 'ndvi', expected, expectedLabel }: {
  points: TrendPoint[]; alerts: HealthAlert[]; labels: Labels; metric?: Metric; expected?: Expected[] | null; expectedLabel?: string;
}) {
  const [hover, setHover] = useState<number | null>(null);
  const s = scaleFor(metric, labels, all);
  const points = all.filter((p) => s.get(p) !== null);
  if (points.length === 0) return null;
  const v = points.map((p) => s.get(p)!);

  const Y = (x: number) => T + (1 - (Math.max(s.min, Math.min(s.max, x)) - s.min) / (s.max - s.min)) * (H - T - B);
  const t = points.map((p) => Date.parse(p.date));
  const t0 = t[0], t1 = t[t.length - 1];
  const X = (ms: number) => (t1 === t0 ? (L + W - R) / 2 : L + ((ms - t0) / (t1 - t0)) * (W - L - R));
  const xs = t.map(X);
  const line = v.map((p, i) => `${i ? 'L' : 'M'}${xs[i].toFixed(1)},${Y(p.mid).toFixed(1)}`).join('');
  const band =
    v.map((p, i) => `${i ? 'L' : 'M'}${xs[i].toFixed(1)},${Y(p.hi).toFixed(1)}`).join('') +
    v.map((_, j) => { const i = v.length - 1 - j; return `L${xs[i].toFixed(1)},${Y(v[i].lo).toFixed(1)}`; }).join('') + 'Z';
  const kinds = metric === 'ndvi' ? ['ndvi-drop', 'low-area-up', 'below-peak'] : metric === 'ndmi' ? ['ndmi-drop'] : ['water-up', 'water-down'];
  const alertDates = new Set(alerts.filter((a) => (a.severity !== 'info' || metric === 'water') && kinds.includes(a.kind)).map((a) => a.date));
  const months = monthTicks(t0, t1);
  const bounds = [s.min, ...s.edges, s.max];
  const h = hover === null ? null : points[hover];
  const hv = hover === null ? null : v[hover];
  const medianLabel = metric === 'ndvi' ? labels.median : metric === 'ndmi' ? labels.moisture : labels.water;
  const exp = metric === 'ndvi' && expected && expectedLabel ? expected.filter((e) => { const ms = Date.parse(e.date); return ms >= t0 && ms <= t1; }) : [];
  const expPath = (k: 'low' | 'high') => exp.map((e, i) => `${i ? 'L' : 'M'}${X(Date.parse(e.date)).toFixed(1)},${Y(e[k]).toFixed(1)}`).join('');
  const expAt = (date: string) => {
    if (exp.length === 0) return null;
    const ms = Date.parse(date);
    return exp.reduce((a, b) => (Math.abs(Date.parse(b.date) - ms) < Math.abs(Date.parse(a.date) - ms) ? b : a));
  };

  return (
    <div className="trend" data-testid={`trend-chart-${metric}`} dir="ltr">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={medianLabel} onMouseLeave={() => setHover(null)} style={{ ['--series' as string]: s.color }}>
        {s.edges.map((e) => (
          <g key={e}>
            <line x1={L} x2={W - R} y1={Y(e)} y2={Y(e)} className="grid" />
            <text x={L - 4} y={Y(e) + 3} className="axis" textAnchor="end">{s.fmt(e)}</text>
          </g>
        ))}
        <text x={L} y={T - 4} className="axis">{s.title}</text>
        {/* Band names sit in the right margin, outside the plot, so they never cover the line. */}
        {s.bands.map((name, i) => (
          <text key={name} x={W - R + 6} y={(Y(bounds[i]) + Y(bounds[i + 1])) / 2 + 3} className="axis">{name}</text>
        ))}
        <line x1={L} x2={W - R} y1={Y(s.min)} y2={Y(s.min)} className="baseline" />
        {months.map((m) => (
          <text key={m.ms} x={X(m.ms)} y={H - 8} className="axis" textAnchor="middle">{m.label}</text>
        ))}
        {s.spread && <path d={band} className="band" />}
        {exp.length > 1 && (
          <g data-testid="trend-expected">
            <path d={expPath('low')} className="expected" />
            <path d={expPath('high')} className="expected" />
          </g>
        )}
        <path d={line} className="line" />
        {hover !== null && <line x1={xs[hover]} x2={xs[hover]} y1={T} y2={Y(s.min)} className="crosshair" />}
        {points.map((p, i) => (
          <circle key={p.date} cx={xs[i]} cy={Y(v[i].mid)} r={alertDates.has(p.date) ? 5.5 : 4}
            className={alertDates.has(p.date) ? 'dot alert' : 'dot'} data-testid={alertDates.has(p.date) ? 'trend-alert-dot' : undefined} />
        ))}
        {points.map((p, i) => {
          const left = i === 0 ? L : (xs[i - 1] + xs[i]) / 2;
          const right = i === points.length - 1 ? W - R : (xs[i] + xs[i + 1]) / 2;
          return <rect key={p.date} x={left} y={T} width={Math.max(1, right - left)} height={H - T - B} fill="transparent"
            onMouseEnter={() => setHover(i)} onFocus={() => setHover(i)} tabIndex={0} />;
        })}
      </svg>
      {h && hv && (
        <div className="tip" data-testid="trend-tip" style={{ left: `${(xs[hover!] / W) * 100}%` }}>
          <b>{h.date}</b>
          <span>{medianLabel}: {s.fmt(hv.mid)}</span>
          {s.spread && <span>{labels.band}: {hv.lo.toFixed(2)}–{hv.hi.toFixed(2)}</span>}
          {metric === 'ndvi' && <span>{labels.low}: {Math.round(h.lowShare * 100)}%</span>}
          {expAt(h.date) && <span>{expectedLabel}: {expAt(h.date)!.low.toFixed(2)}–{expAt(h.date)!.high.toFixed(2)}</span>}
        </div>
      )}
      {exp.length > 1 && (
        <p className="trend-legend" dir="auto">
          <span className="key line-key" /> {medianLabel}
          <span className="key expected-key" /> {expectedLabel}
        </p>
      )}
      <details>
        <summary>{labels.table}</summary>
        <table data-testid="trend-table">
          <thead><tr><th>{labels.date}</th><th>{labels.median}</th><th>{labels.low}</th>{points.some((p) => p.ndmiMedian != null) && <th>{labels.moisture}</th>}{points.some((p) => p.waterShare != null) && <th>{labels.water}</th>}</tr></thead>
          <tbody>
            {points.map((p) => (
              <tr key={p.date}>
                <td>{p.date}</td><td>{p.ndviMedian.toFixed(2)}</td><td>{Math.round(p.lowShare * 100)}%</td>
                {p.ndmiMedian != null && <td>{p.ndmiMedian.toFixed(2)}</td>}
                {p.waterShare != null && <td>{percent(p.waterShare)}</td>}
              </tr>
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
