import { useEffect, useMemo, useState } from 'react';
import { downloadFieldsReport, fields as fetchFields } from './api';
import { num, pct } from './format';
import type { Dict, Lang } from './i18n';
import type { ManyField } from './MapView';
import type { FieldRow, FieldsRequest, FieldsResponse, Geometry } from './types';

const STATUS_COLOR: Record<string, string> = { weak: '#f1a340', moderate: '#a6d96a', good: '#1a9850', bare: '#b35806', none: '#9aa59c' };

type Input = { geoJson?: unknown; kml?: string; count: number; name: string };

/** Counts the polygons in a GeoJSON FeatureCollection or the Placemarks in a KML, without sending anything. */
function countFields(text: string): Input {
  const trimmed = text.trim();
  if (trimmed.startsWith('<')) {
    const count = (trimmed.match(/<Placemark\b/gi) ?? []).length || 1;
    return { kml: trimmed, count, name: '' };
  }
  const geoJson = JSON.parse(trimmed);
  const count = geoJson?.type === 'FeatureCollection'
    ? (geoJson.features ?? []).filter((f: { geometry?: { type?: string } }) => f?.geometry?.type === 'Polygon' || f?.geometry?.type === 'MultiPolygon').length
    : 1;
  return { geoJson, count, name: '' };
}

export default function FieldsPanel({ t, lang, demo, days, maxCloud, opacity, onMap }: {
  t: Dict; lang: Lang; demo: boolean; days: number; maxCloud: number; opacity: number;
  onMap: (many: ManyField[] | null, selected: Geometry | null) => void;
}) {
  const [input, setInput] = useState<Input | null>(null);
  const [inputError, setInputError] = useState<string | null>(null);
  const [result, setResult] = useState<FieldsResponse | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<number | null>(null);
  const [pdfLoading, setPdfLoading] = useState(false);

  function load(text: string, name: string) {
    setResult(null);
    setSelected(null);
    setError(null);
    try {
      const parsed = countFields(text);
      if (parsed.count === 0) throw new Error('no polygons');
      setInput({ ...parsed, name });
      setInputError(null);
    } catch {
      setInput(null);
      setInputError(t.fieldsBadFile);
    }
  }

  function request(): FieldsRequest {
    return { geoJson: input?.geoJson, kml: input?.kml, days, maxCloud, source: demo ? 'demo' : undefined };
  }

  async function run() {
    setError(null);
    setLoading(true);
    setSelected(null);
    try {
      setResult(await fetchFields(request()));
    } catch (e) {
      setResult(null);
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setLoading(false);
    }
  }

  async function pdf() {
    setPdfLoading(true);
    try {
      await downloadFieldsReport(request(), lang);
    } catch (e) {
      setError(e instanceof Error ? e.message : String(e));
    } finally {
      setPdfLoading(false);
    }
  }

  const many = useMemo<ManyField[] | null>(() => result?.fields.map((f) => ({
    geometry: f.field,
    label: `${f.rank}. ${f.name}`,
    color: f.rank - 1 === selected ? '#0b3d1f' : STATUS_COLOR[f.report?.summary.status ?? 'none'],
    overlay: f.report && f.images
      ? {
          url: f.images.ndvi,
          bounds: [[f.report.imageBounds.south, f.report.imageBounds.west], [f.report.imageBounds.north, f.report.imageBounds.east]],
          opacity,
        }
      : null,
  })) ?? null, [result, opacity, selected]);

  useEffect(() => {
    onMap(many, selected != null && result ? result.fields[selected].field : null);
  }, [many, selected]);
  useEffect(() => () => onMap(null, null), []);

  const status = (f: FieldRow) => f.report?.summary.status ?? 'none';

  return (
    <>
      <div className="form">
        <label>
          {t.fieldsFile}
          <input type="file" data-testid="fields-file" accept=".geojson,.json,.kml"
            onChange={async (e) => { const file = e.target.files?.[0]; if (file) load(await file.text(), file.name); }} />
        </label>
        <button className="link" data-testid="fields-sample" onClick={async () => {
          const res = await fetch('/samples/desert-road-pivots.json');
          load(await res.text(), 'sample');
        }}>
          {t.fieldsSample}
        </button>
        {input && <p className="hint" data-testid="fields-count">{t.fieldsLoaded(input.count)}</p>}
        {inputError && <p className="error">{inputError}</p>}
      </div>

      <button className="primary" data-testid="fields-analyze" disabled={!input || loading} onClick={run}>
        {loading ? t.fieldsAnalyzing : t.fieldsAnalyze}
      </button>
      {error && <p className="error" data-testid="fields-error">{error}</p>}

      {result && (
        <section className="result" data-testid="fields-result">
          <h2 data-testid="fields-headline">{lang === 'ar' ? result.headlineAr : result.headlineEn}</h2>
          <p className="hint">{t.fieldsHint}</p>
          <table className="fields">
            <thead>
              <tr><th>{t.fieldsRank}</th><th>{t.fieldsName}</th><th>NDVI</th><th>{t.fieldsWeak}</th><th>{t.fieldsStatus}</th></tr>
            </thead>
            <tbody>
              {result.fields.map((f, i) => (
                <tr key={f.rank} data-testid={`fields-row-${f.rank}`} className={selected === i ? 'on' : ''}
                  onClick={() => setSelected(selected === i ? null : i)}>
                  <td dir="ltr">{f.rank}</td>
                  <td>{f.name}</td>
                  <td dir="ltr">{f.report ? num(f.report.ndvi.mean) : '–'}</td>
                  <td dir="ltr">{f.report ? pct(f.report.classes.find((c) => c.key === 'weak')?.share ?? 0) : '–'}</td>
                  <td><span className="swatch" style={{ background: STATUS_COLOR[status(f)] }} /> {t.status[status(f)]}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {selected != null && (() => {
            const f = result.fields[selected];
            return (
              <div className="field-detail" data-testid="fields-detail">
                <h3>{f.name}</h3>
                {f.report ? (
                  <>
                    <p>{lang === 'ar' ? f.report.summary.headlineAr : f.report.summary.headlineEn}</p>
                    <ul>{(lang === 'ar' ? f.report.summary.detailsAr : f.report.summary.detailsEn).map((d) => <li key={d}>{d}</li>)}</ul>
                    <p className="hint" dir="ltr">{f.report.scene.datetime.slice(0, 10)} · {f.areaHectares} ha · {f.report.scene.id}</p>
                  </>
                ) : <p className="warn" dir="ltr">{f.error}</p>}
              </div>
            );
          })()}
          <button data-testid="fields-pdf" onClick={pdf} disabled={pdfLoading}>{pdfLoading ? t.pdfLoading : t.fieldsPdf}</button>
          <p className="attribution" dir="ltr">{result.fields.find((f) => f.report)?.report?.attribution}</p>
        </section>
      )}
    </>
  );
}
