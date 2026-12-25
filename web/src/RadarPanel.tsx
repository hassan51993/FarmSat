import { useState } from 'react';
import { radar as fetchRadar } from './api';
import type { Dict, Lang } from './i18n';
import type { AnalyzeRequest, RadarResponse } from './types';

const W = 340, H = 170, L = 34, R = 12, T = 14, B = 26;

/** Experimental: Sentinel-1 VH backscatter over time, for weeks when cloud hides the optical images. */
export default function RadarPanel({ t, lang, request, onImage }: {
  t: Dict; lang: Lang; request: () => AnalyzeRequest; onImage: (r: RadarResponse | null) => void;
}) {
  const [data, setData] = useState<RadarResponse | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function run() {
    setError(null);
    setLoading(true);
    try {
      const r = await fetchRadar({ ...request(), days: 90 });
      setData(r);
      onImage(r);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  }

  const pts = data?.radar.points ?? [];
  return (
    <div data-testid="radar-section">
      <p className="hint">{t.radarIntro}</p>
      {!data && (
        <button data-testid="radar" onClick={run} disabled={loading}>{loading ? t.radarLoading : t.radarButton}</button>
      )}
      {error && <p className="error" data-testid="radar-error">{error}</p>}
      {data && (
        <div data-testid="radar-result">
          <p className="warn">{lang === 'ar' ? data.radar.experimentalAr : data.radar.experimental}</p>
          {pts.length === 0 ? <p className="hint">{t.radarEmpty}</p> : <Chart points={pts} label={t.radarVh} />}
          <details>
            <summary>{t.trendTable}</summary>
            <table data-testid="radar-table">
              <thead><tr><th>{t.date}</th><th>VV dB</th><th>VH dB</th></tr></thead>
              <tbody>{pts.map((p) => <tr key={p.date}><td dir="ltr">{p.date}</td><td dir="ltr">{p.vvDb.toFixed(1)}</td><td dir="ltr">{p.vhDb.toFixed(1)}</td></tr>)}</tbody>
            </table>
          </details>
          <p className="hint" dir="ltr">{t.radarOrbit(data.radar.orbitState, data.radar.relativeOrbit, pts.length, data.radar.passesFound)}</p>
          <p className="attribution" dir="ltr">{data.radar.attribution}</p>
        </div>
      )}
    </div>
  );
}

function Chart({ points, label }: { points: RadarResponse['radar']['points']; label: string }) {
  const vh = points.map((p) => p.vhDb);
  const min = Math.floor(Math.min(...vh) - 1), max = Math.ceil(Math.max(...vh) + 1);
  const ts = points.map((p) => Date.parse(p.date));
  const X = (ms: number) => (ts.length === 1 ? (L + W - R) / 2 : L + ((ms - ts[0]) / (ts[ts.length - 1] - ts[0])) * (W - L - R));
  const Y = (v: number) => T + (1 - (v - min) / (max - min)) * (H - T - B);
  const line = points.map((p, i) => `${i ? 'L' : 'M'}${X(ts[i]).toFixed(1)},${Y(p.vhDb).toFixed(1)}`).join('');
  const ticks = [min, Math.round((min + max) / 2), max];
  return (
    <div className="trend" data-testid="radar-chart" dir="ltr">
      <svg viewBox={`0 0 ${W} ${H}`} role="img" aria-label={label} style={{ ['--series' as string]: '#2f6b3a' }}>
        {ticks.map((v) => (
          <g key={v}>
            <line x1={L} x2={W - R} y1={Y(v)} y2={Y(v)} className="grid" />
            <text x={L - 4} y={Y(v) + 3} className="axis" textAnchor="end">{v}</text>
          </g>
        ))}
        <text x={L} y={T - 4} className="axis">{label}</text>
        <text x={L} y={H - 8} className="axis">{points[0].date}</text>
        <text x={W - R} y={H - 8} className="axis" textAnchor="end">{points[points.length - 1].date}</text>
        <path d={line} className="line" />
        {points.map((p, i) => <circle key={p.date} cx={X(ts[i])} cy={Y(p.vhDb)} r={4} className="dot"><title>{`${p.date}: ${p.vhDb.toFixed(1)} dB`}</title></circle>)}
      </svg>
    </div>
  );
}
