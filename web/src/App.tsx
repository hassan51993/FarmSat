import { useMemo, useState } from 'react';
import MapView, { type Overlay } from './MapView';
import Legend from './Legend';
import { analyze } from './api';
import { num, parseLatLon, pct } from './format';
import type { AnalyzeResponse, Geometry, LayerKey } from './types';

const SAMPLE = { latlon: '30.4071, 30.3908', radius: '280' };

const LAYERS: { key: LayerKey; label: string }[] = [
  { key: 'ndvi', label: 'NDVI' },
  { key: 'savi', label: 'SAVI' },
  { key: 'trueColor', label: 'صورة طبيعية' },
];

export default function App() {
  const [mode, setMode] = useState<'draw' | 'coords'>('coords');
  const [drawing, setDrawing] = useState(false);
  const [drawn, setDrawn] = useState<Geometry | null>(null);
  const [latlon, setLatlon] = useState('');
  const [radius, setRadius] = useState('300');
  const [days, setDays] = useState('45');
  const [maxCloud, setMaxCloud] = useState('20');
  const [demo, setDemo] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [result, setResult] = useState<AnalyzeResponse | null>(null);
  const [layer, setLayer] = useState<LayerKey>('ndvi');
  const [opacity, setOpacity] = useState(0.85);

  const point = parseLatLon(latlon);
  const radiusM = Number(radius);
  const circle = useMemo(
    () => (mode === 'coords' && point && radiusM > 0 ? { lat: point[0], lon: point[1], radius: radiusM } : null),
    [mode, point?.[0], point?.[1], radiusM],
  );
  const field = result?.field ?? (mode === 'draw' ? drawn : null);
  const ready = mode === 'draw' ? !!drawn : !!circle;

  const overlay: Overlay | null = result
    ? {
        url: result.images[layer],
        bounds: [
          [result.report.imageBounds.south, result.report.imageBounds.west],
          [result.report.imageBounds.north, result.report.imageBounds.east],
        ],
        opacity,
      }
    : null;

  async function run() {
    setError(null);
    setLoading(true);
    const common = { days: Number(days) || 45, maxCloud: (Number(maxCloud) || 20) / 100, source: demo ? 'demo' : undefined };
    try {
      const req =
        mode === 'draw' && drawn
          ? { geometry: drawn, ...common }
          : { lat: circle!.lat, lon: circle!.lon, radiusMeters: circle!.radius, ...common };
      setResult(await analyze(req));
    } catch (e) {
      setResult(null);
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  }

  function reset() {
    setResult(null);
    setError(null);
  }

  const r = result?.report;
  return (
    <div className="app">
      <MapView
        field={field}
        circle={result ? null : circle}
        overlay={overlay}
        drawing={drawing}
        onDrawn={(g) => {
          setDrawn(g);
          setDrawing(false);
          reset();
        }}
      />
      <aside className="panel">
        <header>
          <h1>FarmSat</h1>
          <p className="tagline">حالة الزرع في أرضك من صور القمر الصناعي المجانية</p>
          <p className="wip" data-testid="wip">
            نسخة تجريبية، لسه مش نهائية ومتنفعش لشغل حقيقي. <span dir="ltr">Work in progress, not for production use.</span>
          </p>
        </header>

        <section>
          <h2>١. حدّد الأرض</h2>
          <div className="tabs">
            <button className={mode === 'coords' ? 'on' : ''} onClick={() => { setMode('coords'); setDrawing(false); reset(); }}>
              إحداثيات
            </button>
            <button className={mode === 'draw' ? 'on' : ''} onClick={() => { setMode('draw'); reset(); }}>
              ارسم على الخريطة
            </button>
          </div>
          {mode === 'coords' ? (
            <div className="form">
              <label>
                خط العرض، خط الطول
                <input data-testid="latlon" dir="ltr" placeholder="30.4071, 30.3908" value={latlon}
                  onChange={(e) => { setLatlon(e.target.value); reset(); }} />
              </label>
              <label>
                نص القطر بالمتر
                <input data-testid="radius" dir="ltr" type="number" min={20} max={20000} value={radius}
                  onChange={(e) => { setRadius(e.target.value); reset(); }} />
              </label>
              <button className="link" data-testid="sample" onClick={() => { setLatlon(SAMPLE.latlon); setRadius(SAMPLE.radius); reset(); }}>
                جرّب على حقل عيّنة
              </button>
              {latlon && !point && <p className="error">اكتب الرقمين كده: 30.4071, 30.3908</p>}
            </div>
          ) : (
            <div className="form">
              <button data-testid="draw" onClick={() => setDrawing(true)} disabled={drawing}>
                {drawing ? 'دوس على الخريطة لكل ركن، وارجع لأول نقطة عشان تقفل' : drawn ? 'ارسم من جديد' : 'ابدأ الرسم'}
              </button>
              {drawn && <p className="hint">الحدود جاهزة.</p>}
            </div>
          )}
        </section>

        <section>
          <h2>٢. الإعدادات</h2>
          <div className="row">
            <label>
              آخر كام يوم
              <input dir="ltr" type="number" min={5} max={365} value={days} onChange={(e) => setDays(e.target.value)} />
            </label>
            <label>
              أقصى سحاب %
              <input dir="ltr" type="number" min={0} max={100} value={maxCloud} onChange={(e) => setMaxCloud(e.target.value)} />
            </label>
          </div>
          <label className="check">
            <input type="checkbox" data-testid="demo" checked={demo} onChange={(e) => setDemo(e.target.checked)} />
            بيانات تجريبية (من غير إنترنت)
          </label>
        </section>

        <button className="primary" data-testid="analyze" disabled={!ready || loading} onClick={run}>
          {loading ? 'بنجيب الصورة ونحسب…' : 'حلّل الأرض'}
        </button>
        {error && <p className="error" data-testid="error">{error}</p>}

        {r && (
          <section className="result" data-testid="result">
            <h2 data-testid="summary">{r.summary.headlineAr}</h2>
            <ul>{r.summary.detailsAr.map((d) => <li key={d}>{d}</li>)}</ul>
            <p className="en" dir="ltr">{r.summary.headlineEn}</p>

            <div className="tabs">
              {LAYERS.map((l) => (
                <button key={l.key} data-testid={`layer-${l.key}`} className={layer === l.key ? 'on' : ''} onClick={() => setLayer(l.key)}>
                  {l.label}
                </button>
              ))}
            </div>
            <label>
              الشفافية
              <input type="range" min={0} max={1} step={0.05} value={opacity} onChange={(e) => setOpacity(Number(e.target.value))} />
            </label>
            {layer !== 'trueColor' && <Legend legend={r.legend} />}

            <div className="classes">
              {r.classes.map((c) => (
                <div key={c.key} className="class-row">
                  <span className="swatch" style={{ background: c.color }} />
                  <span>{c.labelAr}</span>
                  <span className="bar"><i style={{ width: pct(c.share), background: c.color }} /></span>
                  <span dir="ltr">{pct(c.share)}</span>
                </div>
              ))}
            </div>

            <table>
              <tbody>
                <tr><td>تاريخ الصورة</td><td dir="ltr" data-testid="date">{r.scene.datetime.slice(0, 10)}</td></tr>
                <tr><td>المساحة</td><td dir="ltr">{r.field.areaHectares} ha</td></tr>
                <tr><td>سحاب فوق الأرض</td><td dir="ltr">{pct(r.fieldCloudFraction)}</td></tr>
                <tr><td>NDVI متوسط</td><td dir="ltr">{num(r.ndvi.mean)}</td></tr>
                <tr><td>SAVI متوسط</td><td dir="ltr">{num(r.savi.mean)}</td></tr>
                <tr><td>المصدر</td><td dir="ltr">{r.scene.source} · {r.scene.id}</td></tr>
              </tbody>
            </table>
            {r.warnings.map((w) => <p className="warn" key={w} dir="ltr">{w}</p>)}
            <p className="attribution" dir="ltr">{r.attribution}</p>
          </section>
        )}
      </aside>
    </div>
  );
}
