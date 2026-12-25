import { useEffect, useMemo, useState } from 'react';
import MapView, { type ManyField, type Overlay } from './MapView';
import FieldsPanel from './FieldsPanel';
import RadarPanel from './RadarPanel';
import Legend from './Legend';
import TrendChart, { type Metric } from './TrendChart';
import CompareView from './CompareView';
import SimpleResult, { type SinceLast } from './SimpleResult';
import { fieldOf, loadFields, newId, sameField, storeFields, type SavedField } from './savedFields';
import { analyze, compare as fetchCompare, downloadExport, downloadReport, trend as fetchTrend, weather as fetchWeather } from './api';
import WeatherCard from './WeatherCard';
import ZonesCard from './ZonesCard';
import PlaceSearch from './PlaceSearch';
import CropCard from './CropCard';
import { CROPS, cropOf, isPerennial } from './crops';
import { cellAt, num, parseLatLon, pct, sinceLast } from './format';
import { dictionaries, initialLang, initialView, saveLang, saveView, type Lang, type View } from './i18n';
import type { AnalyzeRequest, AnalyzeResponse, CompareResponse, Geometry, LayerKey, RadarResponse, Trend, WeatherResponse } from './types';

const SAMPLE = { latlon: '30.4071, 30.3908', radius: '280' };

export default function App() {
  const [lang, setLang] = useState<Lang>(initialLang);
  const t = dictionaries[lang];
  useEffect(() => saveLang(lang), [lang]);
  const [view, setView] = useState<View>(initialView);
  useEffect(() => saveView(view), [view]);
  const simple = view === 'simple';
  const [saved, setSaved] = useState<SavedField[]>(loadFields);
  const [saveName, setSaveName] = useState('');
  const [saveMsg, setSaveMsg] = useState<string | null>(null);
  const [since, setSince] = useState<SinceLast>(null);
  const [gpsLoading, setGpsLoading] = useState(false);
  const [gpsError, setGpsError] = useState<string | null>(null);
  const [weather, setWeather] = useState<WeatherResponse | null>(null);
  const [exportLoading, setExportLoading] = useState(false);
  const [goTo, setGoTo] = useState<{ lat: number; lon: number; zoom: number } | null>(null);
  const [online, setOnline] = useState(() => navigator.onLine);
  useEffect(() => {
    const on = () => setOnline(true), off = () => setOnline(false);
    window.addEventListener('online', on);
    window.addEventListener('offline', off);
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off); };
  }, []);
  const [weatherError, setWeatherError] = useState<string | null>(null);
  const LAYERS: { key: LayerKey; label: string }[] = [
    { key: 'ndvi', label: 'NDVI' },
    { key: 'savi', label: 'SAVI' },
    { key: 'ndmi', label: t.ndmi },
    { key: 'ndwi', label: t.ndwi },
    { key: 'trueColor', label: t.trueColor },
    { key: 'change', label: t.layerChange },
    { key: 'radar', label: t.radarLayer },
    { key: 'zones', label: t.zonesLayer },
  ];

  const [mode, setMode] = useState<'draw' | 'coords' | 'fields'>('coords');
  const [many, setMany] = useState<ManyField[] | null>(null);
  const [manyPick, setManyPick] = useState<Geometry | null>(null);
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
  const [trend, setTrend] = useState<Trend | null>(null);
  const [trendLoading, setTrendLoading] = useState(false);
  const [trendError, setTrendError] = useState<string | null>(null);
  const [metric, setMetric] = useState<Metric>('ndvi');
  const [pdfLoading, setPdfLoading] = useState(false);
  const [pdfError, setPdfError] = useState<string | null>(null);
  const [beforeDate, setBeforeDate] = useState('');
  const [afterDate, setAfterDate] = useState('');
  const [cmp, setCmp] = useState<CompareResponse | null>(null);
  const [cmpLoading, setCmpLoading] = useState(false);
  const [cmpError, setCmpError] = useState<string | null>(null);
  const [radarData, setRadarData] = useState<RadarResponse | null>(null);
  const [crop, setCrop] = useState('');
  const [planted, setPlanted] = useState('');

  const point = parseLatLon(latlon);
  const radiusM = Number(radius);
  const circle = useMemo(
    () => (mode === 'coords' && point && radiusM > 0 ? { lat: point[0], lon: point[1], radius: radiusM } : null),
    [mode, point?.[0], point?.[1], radiusM],
  );
  const field = result?.field ?? (mode === 'draw' ? drawn : null);
  const needDate = !!crop && !isPerennial(crop) && !planted;
  const ready = (mode === 'draw' ? !!drawn : !!circle) && !needDate;

  const has = (k: LayerKey) => (k === 'ndmi' ? !!result?.images.ndmi : k === 'ndwi' ? !!result?.images.ndwi : k === 'change' ? !!cmp : k === 'radar' ? !!radarData?.image : k === 'zones' ? !!result?.images.zones : true);
  const layers = LAYERS.filter((l) => has(l.key));
  const shown: LayerKey = has(layer) ? layer : 'ndvi';
  const overlay: Overlay | null = result
    ? {
        url: shown === 'change' ? cmp!.changeImage : shown === 'radar' ? radarData!.image! : (result.images[shown as keyof typeof result.images] ?? result.images.ndvi),
        bounds: (() => {
          const b = shown === 'radar' && radarData ? radarData.radar.imageBounds : result.report.imageBounds;
          return [[b.south, b.west], [b.north, b.east]] as [[number, number], [number, number]];
        })(),
        opacity,
      }
    : null;

  function fieldRequest(extra: { days?: number; maxCloud?: number }): AnalyzeRequest {
    const common = { ...extra, source: demo ? 'demo' : undefined, ...cropOf(crop, planted) };
    return mode === 'draw' && drawn
      ? { geometry: drawn, ...common }
      : { lat: circle!.lat, lon: circle!.lon, radiusMeters: circle!.radius, ...common };
  }

  async function run(override?: AnalyzeRequest) {
    setError(null);
    setSince(null);
    setSaveMsg(null);
    setWeather(null);
    setWeatherError(null);
    setLoading(true);
    setTrend(null);
    setTrendError(null);
    setCmp(null);
    setCmpError(null);
    setRadarData(null);
    try {
      const req = override ?? fieldRequest({ days: Number(days) || 45, maxCloud: (Number(maxCloud) || 20) / 100 });
      const res = await analyze(req);
      setResult(res);
      remember(req, res);
      // The weather does not hold up the result: it comes in on its own, and a failure only hides it.
      fetchWeather(req).then(setWeather, () => setWeatherError(t.weatherError));
      // Start the comparison at the image just found and about three months before it.
      const shot = new Date(res.report.scene.datetime.slice(0, 10) + 'T00:00:00Z');
      setAfterDate(shot.toISOString().slice(0, 10));
      setBeforeDate(new Date(shot.getTime() - 90 * 86_400_000).toISOString().slice(0, 10));
    } catch (e) {
      setResult(null);
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  }

  /** If this field is saved, say what changed since the last visit, and keep this visit as the new last one. */
  function remember(req: AnalyzeRequest, res: AnalyzeResponse) {
    const plain = res.report.plain;
    if (!plain) return;
    const f = fieldOf(req);
    const list = loadFields();
    const i = list.findIndex((s) => sameField(s.req, f));
    if (i < 0) return;
    const healthy = res.report.classes.find((c) => c.key === 'healthy')?.share ?? 0;
    const now = { imageDate: res.report.scene.datetime.slice(0, 10), light: plain.light, healthy, checked: new Date().toISOString().slice(0, 10) };
    const last = list[i].last;
    if (last) setSince({ kind: sinceLast(last, now), date: last.imageDate, before: last.healthy, now: healthy });
    list[i] = { ...list[i], last: now };
    storeFields(list);
    setSaved(list);
  }

  function saveThisField() {
    if (!result?.report.plain) return;
    const f = fieldOf(fieldRequest({}));
    const list = loadFields().filter((s) => !sameField(s.req, f));
    const healthy = result.report.classes.find((c) => c.key === 'healthy')?.share ?? 0;
    list.push({
      id: newId(),
      name: saveName.trim() || t.fieldNameDefault(list.length + 1),
      req: f,
      ...cropOf(crop, planted),
      last: { imageDate: result.report.scene.datetime.slice(0, 10), light: result.report.plain.light, healthy, checked: new Date().toISOString().slice(0, 10) },
    });
    storeFields(list);
    setSaved(list);
    setSaveName('');
    setSaveMsg(t.saveDone);
  }

  function openSaved(f: SavedField) {
    reset();
    setCrop(f.crop ?? '');
    setPlanted(f.planted ?? '');
    if ('geometry' in f.req) {
      setMode('draw');
      setDrawn(f.req.geometry);
    } else {
      setMode('coords');
      setLatlon(`${f.req.lat}, ${f.req.lon}`);
      setRadius(String(f.req.radiusMeters));
    }
    void run({ ...f.req, days: Number(days) || 45, maxCloud: (Number(maxCloud) || 20) / 100, name: f.name, ...cropOf(f.crop ?? '', f.planted ?? '') } as AnalyzeRequest);
  }

  function removeSaved(id: string) {
    const list = loadFields().filter((s) => s.id !== id);
    storeFields(list);
    setSaved(list);
  }

  function locateMe() {
    setGpsError(null);
    if (!navigator.geolocation) { setGpsError(t.gpsError); return; }
    setGpsLoading(true);
    navigator.geolocation.getCurrentPosition(
      (p) => {
        setGpsLoading(false);
        setMode('coords');
        setLatlon(`${p.coords.latitude.toFixed(5)}, ${p.coords.longitude.toFixed(5)}`);
        reset();
      },
      () => { setGpsLoading(false); setGpsError(t.gpsError); },
      { enableHighAccuracy: true, timeout: 15000 },
    );
  }

  function explain(lat: number, lon: number): string | null {
    if (!result?.cells || mode === 'fields') return null;
    const c = cellAt(result.cells, result.report.imageBounds, lat, lon);
    if (c === null) return null;
    return t.spot[c === '.' ? 'none' : c] ?? null;
  }

  async function runTrend() {
    setTrendError(null);
    setTrendLoading(true);
    try {
      setTrend(await fetchTrend(fieldRequest({ days: 180 })));
    } catch (e) {
      setTrendError(e instanceof Error ? e.message : String(e));
    } finally {
      setTrendLoading(false);
    }
  }

  async function runCompare() {
    setCmpError(null);
    setCmpLoading(true);
    try {
      const c = await fetchCompare(fieldRequest({ maxCloud: (Number(maxCloud) || 20) / 100 }), beforeDate, afterDate);
      setCmp(c);
      setLayer('change');
    } catch (e) {
      setCmpError(e instanceof Error ? e.message : String(e));
    } finally {
      setCmpLoading(false);
    }
  }

  async function runPdf() {
    setPdfError(null);
    setPdfLoading(true);
    try {
      await downloadReport(fieldRequest({ days: Number(days) || 45, maxCloud: (Number(maxCloud) || 20) / 100 }), lang);
    } catch (e) {
      setPdfError(e instanceof Error ? e.message : String(e));
    } finally {
      setPdfLoading(false);
    }
  }

  async function runExport() {
    setPdfError(null);
    setExportLoading(true);
    try {
      await downloadExport(fieldRequest({ days: Number(days) || 45, maxCloud: (Number(maxCloud) || 20) / 100 }));
    } catch (e) {
      setPdfError(e instanceof Error ? e.message : String(e));
    } finally {
      setExportLoading(false);
    }
  }

  function reset() {
    setResult(null);
    setWeather(null);
    setWeatherError(null);
    setError(null);
    setTrend(null);
    setTrendError(null);
    setCmp(null);
    setCmpError(null);
    setRadarData(null);
  }

  const r = result?.report;
  return (
    <div className="app">
      <MapView
        field={mode === 'fields' ? manyPick : field}
        many={mode === 'fields' ? many ?? undefined : undefined}
        circle={result || mode === 'fields' ? null : circle}
        overlay={mode === 'fields' ? null : overlay}
        drawing={drawing}
        onDrawn={(g) => {
          setDrawn(g);
          setDrawing(false);
          reset();
        }}
        explain={explain}
        goTo={goTo}
      />
      <aside className={`panel ${view}`}>
        <header>
          <h1>FarmSat</h1>
          <button className="lang" data-testid="lang" onClick={() => setLang(lang === 'ar' ? 'en' : 'ar')}>{t.language}</button>
          <p className="tagline">{t.tagline}</p>
          <p className="wip" data-testid="wip" dir="ltr">{t.wip}</p>
          {!online && <p className="wip" data-testid="offline">{t.offline}</p>}
          <p className="view-toggle">
            <button className="link" data-testid="view" onClick={() => { setView(simple ? 'expert' : 'simple'); if (!simple) setMode((m) => (m === 'fields' ? 'coords' : m)); }}>
              {simple ? t.viewExpert : t.viewSimple}
            </button>
          </p>
        </header>

        {saved.length > 0 && (
          <section data-testid="my-fields">
            <h2>{t.myFields}</h2>
            <div className="my-fields">
              {saved.map((f) => (
                <span className="saved" key={f.id}>
                  <button data-testid={`saved-${f.id}`} onClick={() => openSaved(f)} disabled={loading}>
                    {f.last && <span className="dot" style={{ background: { green: '#1a9850', yellow: '#e0a800', red: '#c62828', grey: '#8a948b' }[f.last.light] }} />} {f.name}
                  </button>
                  <button className="link" onClick={() => removeSaved(f.id)} aria-label={`${t.removeField} ${f.name}`}>{t.removeField}</button>
                </span>
              ))}
            </div>
          </section>
        )}

        <section>
          <h2>{t.step1}</h2>
          <div className="tabs">
            <button className={mode === 'coords' ? 'on' : ''} onClick={() => { setMode('coords'); setDrawing(false); reset(); }}>
              {t.coords}
            </button>
            <button className={mode === 'draw' ? 'on' : ''} onClick={() => { setMode('draw'); reset(); }}>
              {t.drawTab}
            </button>
            {!simple && <button data-testid="tab-fields" className={mode === 'fields' ? 'on' : ''} onClick={() => { setMode('fields'); setDrawing(false); reset(); }}>
              {t.fieldsTab}
            </button>}
          </div>
          {mode !== 'fields' && <PlaceSearch t={t} lang={lang} onPick={(p) => { reset(); setGoTo({ lat: p.lat, lon: p.lon, zoom: 14 }); }} />}
          {mode === 'fields' ? null : mode === 'coords' ? (
            <div className="form">
              <label>
                {t.latlon}
                <input data-testid="latlon" dir="ltr" placeholder="30.4071, 30.3908" value={latlon}
                  onChange={(e) => { setLatlon(e.target.value); reset(); }} />
              </label>
              <label>
                {t.radius}
                <input data-testid="radius" dir="ltr" type="number" min={20} max={20000} value={radius}
                  onChange={(e) => { setRadius(e.target.value); reset(); }} />
              </label>
              <button className="link" data-testid="sample" onClick={() => { setLatlon(SAMPLE.latlon); setRadius(SAMPLE.radius); reset(); }}>
                {t.sample}
              </button>
              <button data-testid="gps" onClick={locateMe} disabled={gpsLoading}>{gpsLoading ? t.gpsLoading : t.gps}</button>
              {gpsError && <p className="error" data-testid="gps-error">{gpsError}</p>}
              {latlon && !point && <p className="error">{t.latlonHelp}</p>}
            </div>
          ) : (
            <div className="form">
              <button data-testid="draw" onClick={() => setDrawing(true)} disabled={drawing}>
                {drawing ? t.drawing : drawn ? t.drawAgain : t.drawStart}
              </button>
              {drawn && <p className="hint">{t.drawnReady}</p>}
            </div>
          )}
          {mode !== 'fields' && (
            <div className="crop-pick">
              <label>
                {t.cropLabel}
                <select data-testid="crop" value={crop} onChange={(e) => { setCrop(e.target.value); reset(); }}>
                  <option value="">{t.cropNone}</option>
                  {CROPS.map((c) => <option key={c.key} value={c.key}>{lang === 'ar' ? c.ar : c.en}</option>)}
                </select>
              </label>
              {crop && !isPerennial(crop) && (
                <label>
                  {t.plantedLabel}
                  <input type="date" dir="ltr" data-testid="planted" value={planted} max={new Date().toISOString().slice(0, 10)}
                    onChange={(e) => { setPlanted(e.target.value); reset(); }} />
                </label>
              )}
              {needDate && <p className="hint" data-testid="planted-needed">{t.plantedNeeded}</p>}
            </div>
          )}
        </section>

        {!simple && <section>
          <h2>{t.step2}</h2>
          <div className="row">
            <label>
              {t.days}
              <input dir="ltr" type="number" min={5} max={365} value={days} onChange={(e) => setDays(e.target.value)} />
            </label>
            <label>
              {t.maxCloud}
              <input dir="ltr" type="number" min={0} max={100} value={maxCloud} onChange={(e) => setMaxCloud(e.target.value)} />
            </label>
          </div>
          <label className="check">
            <input type="checkbox" data-testid="demo" checked={demo} onChange={(e) => setDemo(e.target.checked)} />
            {t.demo}
          </label>
        </section>}

        {mode === 'fields' && (
          <FieldsPanel t={t} lang={lang} demo={demo} days={Number(days) || 45} maxCloud={(Number(maxCloud) || 20) / 100}
            opacity={opacity} onMap={(m, pick) => { setMany(m); setManyPick(pick); }} />
        )}

        {mode !== 'fields' && <button className="primary" data-testid="analyze" disabled={!ready || loading} onClick={() => run()}>
          {loading ? t.analyzing : t.analyze}
        </button>}
        {error && <p className="error" data-testid="error">{error}</p>}

        {r && mode !== 'fields' && simple && (
          <section className="result" data-testid="result">
            {r.plain && <SimpleResult plain={r.plain} imageDate={r.scene.datetime.slice(0, 10)} since={since} t={t} lang={lang} />}
            {weather && <WeatherCard data={weather} t={t} lang={lang} table={false} />}
            {weatherError && <p className="hint" data-testid="weather-error">{weatherError}</p>}
            {r.zones && result!.images.zones && (
              <>
                <button data-testid="zones-toggle" onClick={() => setLayer(shown === 'zones' ? 'ndvi' : 'zones')}>
                  {shown === 'zones' ? t.zonesHide : t.zonesShow}
                </button>
                {shown === 'zones' && <ZonesCard data={r.zones} t={t} lang={lang} />}
              </>
            )}
            <div className="save-row">
              <label>
                {t.saveName}
                <input data-testid="save-name" value={saveName} placeholder={t.fieldNameDefault(saved.length + 1)} onChange={(e) => setSaveName(e.target.value)} />
              </label>
              <button data-testid="save-field" onClick={saveThisField}>{t.saveField}</button>
            </div>
            {saveMsg && <p className="hint" data-testid="save-msg">{saveMsg}</p>}
            <button className="primary" data-testid="pdf" onClick={runPdf} disabled={pdfLoading}>{pdfLoading ? t.pdfLoading : t.pdf}</button>
            {pdfError && <p className="error" data-testid="pdf-error">{pdfError}</p>}
            {!trend && (
              <button className="primary" data-testid="trend" onClick={runTrend} disabled={trendLoading}>
                {trendLoading ? t.trendLoading : t.trendSimple}
              </button>
            )}
            {trendError && <p className="error" data-testid="trend-error">{trendError}</p>}
            {trend && (
              <div data-testid="trend-result">
                <h2>{t.trendSimple}</h2>
                {trend.alerts.map((a) => (
                  <p key={a.kind} className={`alert-box ${a.severity}`} data-testid={`alert-${a.kind}`}>
                    {a.severity !== 'info' && <b>! </b>}
                    {lang === 'ar' ? a.messageAr : a.messageEn}
                  </p>
                ))}
                {trend.alerts.length === 0 && trend.points.length > 0 && <p className="hint">{t.noAlerts}</p>}
                {trend.points.length > 0 && (
                  <TrendChart points={trend.points} alerts={trend.alerts} metric="ndvi" expected={trend.expected} expectedLabel={r.crop ? `${t.cropExpected}: ${lang === 'ar' ? r.crop.nameAr : r.crop.nameEn}` : undefined}
                    labels={{ median: t.trendMedian, band: t.trendBand, low: t.trendLow, date: t.date, table: t.trendTable,
                      moisture: t.trendMoisture, classes: t.classesY, wetness: t.wetness, water: t.trendWater, waterBands: t.waterBands }} />
                )}
              </div>
            )}
          </section>
        )}

        {r && mode !== 'fields' && !simple && (
          <section className="result" data-testid="result">
            <h2 data-testid="summary">{lang === 'ar' ? r.summary.headlineAr : r.summary.headlineEn}</h2>
            <ul>{(lang === 'ar' ? r.summary.detailsAr : r.summary.detailsEn).map((d) => <li key={d}>{d}</li>)}</ul>
            {r.crop && <CropCard data={r.crop} t={t} lang={lang} />}

            <div className="tabs">
              {layers.map((l) => (
                <button key={l.key} data-testid={`layer-${l.key}`} className={shown === l.key ? 'on' : ''} onClick={() => setLayer(l.key)}>
                  {l.label}
                </button>
              ))}
            </div>
            <label>
              {t.opacity}
              <input type="range" data-testid="opacity" min={0} max={1} step={0.05} value={opacity} onChange={(e) => setOpacity(Number(e.target.value))} />
            </label>
            {shown === 'zones' && r.zones
              ? <ZonesCard data={r.zones} t={t} lang={lang} />
              : shown === 'radar' && radarData
              ? <Legend legend={radarData.radar.legend} low={t.legendSmooth} high={t.legendRough} />
              : shown === 'change' && cmp
              ? <Legend legend={cmp.changeLegend} low={t.legendLoss} high={t.legendGain} midLabel={t.legendSame} />
              : shown === 'ndmi' && r.moistureLegend
                ? <Legend legend={r.moistureLegend} low={t.legendDry} high={t.legendWet} />
              : shown === 'ndwi' && r.waterLegend
                ? <Legend legend={r.waterLegend} low={t.legendLand} high={t.legendWater} />
                : shown !== 'trueColor' && <Legend legend={r.legend} low={t.legendLow} high={t.legendHigh} />}

            <div className="classes">
              {r.classes.map((c) => (
                <div key={c.key} className="class-row">
                  <span className="swatch" style={{ background: c.color }} />
                  <span>{lang === 'ar' ? c.labelAr : c.labelEn}</span>
                  <span className="bar"><i style={{ width: pct(c.share), background: c.color }} /></span>
                  <span dir="ltr">{pct(c.share)}</span>
                </div>
              ))}
            </div>

            <table>
              <tbody>
                <tr><td>{t.imageDate}</td><td dir="ltr" data-testid="date">{r.scene.datetime.slice(0, 10)}</td></tr>
                <tr><td>{t.area}</td><td dir="ltr">{r.field.areaHectares} ha</td></tr>
                <tr><td>{t.cloudOverField}</td><td dir="ltr">{pct(r.fieldCloudFraction)}</td></tr>
                <tr><td>{t.ndviMean}</td><td dir="ltr">{num(r.ndvi.mean)}</td></tr>
                <tr><td>{t.saviMean}</td><td dir="ltr">{num(r.savi.mean)}</td></tr>
                {r.ndmi && <tr><td>{t.ndmiMean}</td><td dir="ltr" data-testid="ndmi">{num(r.ndmi.mean)}</td></tr>}
                {r.waterShare != null && <tr><td>{t.waterShare}</td><td dir="ltr" data-testid="water">{pct(r.waterShare)}</td></tr>}
                <tr><td>{t.source}</td><td dir="ltr">{r.scene.source} · {r.scene.id}</td></tr>
              </tbody>
            </table>
            {r.warnings.map((w) => <p className="warn" key={w} dir="ltr">{w}</p>)}
            <p className="attribution" dir="ltr">{r.attribution}</p>
            {weather && <WeatherCard data={weather} t={t} lang={lang} table />}
            {weatherError && <p className="hint" data-testid="weather-error">{weatherError}</p>}
            <div className="tabs">
              <button data-testid="pdf" onClick={runPdf} disabled={pdfLoading}>{pdfLoading ? t.pdfLoading : t.pdf}</button>
              <button data-testid="export" onClick={runExport} disabled={exportLoading}>{exportLoading ? t.exportLoading : t.exportZip}</button>
            </div>
            {pdfError && <p className="error" data-testid="pdf-error">{pdfError}</p>}

            <h2>{t.trendTitle}</h2>
            {!trend && (
              <button data-testid="trend" onClick={runTrend} disabled={trendLoading}>
                {trendLoading ? t.trendLoading : t.trendButton}
              </button>
            )}
            {trendError && <p className="error" data-testid="trend-error">{trendError}</p>}
            {trend && (
              <div data-testid="trend-result">
                {trend.alerts.map((a) => (
                  <p key={a.kind} className={`alert-box ${a.severity}`} data-testid={`alert-${a.kind}`}>
                    {a.severity !== 'info' && <b>! </b>}
                    {lang === 'ar' ? a.messageAr : a.messageEn}
                  </p>
                ))}
                {trend.alerts.length === 0 && trend.points.length > 0 && <p className="hint">{t.noAlerts}</p>}
                {trend.points.length === 0 ? (
                  <p className="hint">{t.trendEmpty}</p>
                ) : (
                  <>
                    {trend.points.some((p) => p.ndmiMedian != null || p.waterShare != null) && (
                      <div className="tabs">
                        <button data-testid="metric-ndvi" className={metric === 'ndvi' ? 'on' : ''} onClick={() => setMetric('ndvi')}>{t.metricNdvi}</button>
                        {trend.points.some((p) => p.ndmiMedian != null) &&
                          <button data-testid="metric-ndmi" className={metric === 'ndmi' ? 'on' : ''} onClick={() => setMetric('ndmi')}>{t.metricNdmi}</button>}
                        {trend.points.some((p) => p.waterShare != null) &&
                          <button data-testid="metric-water" className={metric === 'water' ? 'on' : ''} onClick={() => setMetric('water')}>{t.metricWater}</button>}
                      </div>
                    )}
                    <TrendChart points={trend.points} alerts={trend.alerts} metric={metric} expected={trend.expected}
                      expectedLabel={r.crop ? `${t.cropExpected}: ${lang === 'ar' ? r.crop.nameAr : r.crop.nameEn}` : undefined}
                      labels={{ median: t.trendMedian, band: t.trendBand, low: t.trendLow, date: t.date, table: t.trendTable,
                        moisture: t.trendMoisture, classes: t.classesY, wetness: t.wetness, water: t.trendWater, waterBands: t.waterBands }} />
                  </>
                )}
                <p className="hint">{t.trendSummary(trend.points.length, trend.scenesFound, trend.scenesSkippedForCloud)}</p>
                {trend.warnings.map((w) => <p className="warn" key={w} dir="ltr">{w}</p>)}
                <p className="attribution" dir="ltr">{trend.attribution}</p>
              </div>
            )}

            <h2>{t.radarTitle}</h2>
            <RadarPanel t={t} lang={lang} request={() => fieldRequest({})} onImage={(d) => { setRadarData(d); if (d?.image) setLayer('radar'); }} />

            <h2>{t.compareTitle}</h2>
            <div className="row">
              <label>
                {t.compareBefore}
                <input type="date" dir="ltr" data-testid="compare-before-date" value={beforeDate} max={afterDate || undefined}
                  onChange={(e) => { setBeforeDate(e.target.value); setCmp(null); }} />
              </label>
              <label>
                {t.compareAfter}
                <input type="date" dir="ltr" data-testid="compare-after-date" value={afterDate} min={beforeDate || undefined}
                  onChange={(e) => { setAfterDate(e.target.value); setCmp(null); }} />
              </label>
            </div>
            <p className="hint">{t.compareHint}</p>
            <button data-testid="compare" onClick={runCompare} disabled={cmpLoading || !beforeDate || !afterDate || beforeDate === afterDate}>
              {cmpLoading ? t.compareLoading : t.compareButton}
            </button>
            {cmpError && <p className="error" data-testid="compare-error">{cmpError}</p>}
            {cmp && (
              <CompareView data={cmp} lang={lang} labels={{
                before: t.compareBefore, after: t.compareAfter, change: t.compareChange, ndvi: t.compareNdvi,
                loss: t.legendLoss, gain: t.legendGain, same: t.legendSame, mean: t.compareMean, shares: t.compareShares,
              }} />
            )}
          </section>
        )}
      </aside>
    </div>
  );
}
