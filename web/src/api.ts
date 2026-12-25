import type { AnalyzeRequest, AnalyzeResponse, CompareResponse, FieldsRequest, FieldsResponse, RadarResponse, Trend, WeatherResponse } from './types';

export class ApiError extends Error {}

export async function analyze(req: AnalyzeRequest, signal?: AbortSignal): Promise<AnalyzeResponse> {
  return post<AnalyzeResponse>('/api/analyze', req, signal);
}

export async function trend(req: AnalyzeRequest, signal?: AbortSignal): Promise<Trend> {
  return (await post<{ trend: Trend }>('/api/trend', req, signal)).trend;
}

/** The clearest image near each date and the NDVI change between them. Dates are yyyy-mm-dd. */
export async function compare(req: AnalyzeRequest, before: string, after: string, signal?: AbortSignal): Promise<CompareResponse> {
  return post<CompareResponse>('/api/compare', { ...req, before, after }, signal);
}

/** Experimental: Sentinel-1 radar backscatter over time, which sees through cloud. */
export async function radar(req: AnalyzeRequest & { days?: number }, signal?: AbortSignal): Promise<RadarResponse> {
  return post<RadarResponse>('/api/radar', req, signal);
}

export type Place = { name: string; region: string | null; country: string | null; lat: number; lon: number; kind: string | null };

/** A town or village by name (Open-Meteo geocoding, free, no key). */
export async function places(q: string, lang: 'ar' | 'en', signal?: AbortSignal): Promise<Place[]> {
  const res = await fetch(`/api/places?q=${encodeURIComponent(q)}&lang=${lang}`, { signal });
  if (!res.ok) throw new ApiError(await errorMessage(res));
  return (await res.json()).places as Place[];
}

/** The week's weather at the field, from Open-Meteo (free, no key). */
export async function weather(req: AnalyzeRequest, signal?: AbortSignal): Promise<WeatherResponse> {
  return post<WeatherResponse>('/api/weather', req, signal);
}

/** Several fields at once, ranked so the one that needs a look comes first. */
export async function fields(req: FieldsRequest, signal?: AbortSignal): Promise<FieldsResponse> {
  return post<FieldsResponse>('/api/fields', req, signal);
}

/** Downloads the several-fields PDF: a ranked table, then a page per field. */
export async function downloadFieldsReport(req: FieldsRequest, lang: 'ar' | 'en'): Promise<void> {
  await download('/api/fields/report', { ...req, lang }, `farmsat-fields-${lang}.pdf`);
}

async function download(url: string, body: unknown, name: string): Promise<void> {
  const res = await fetch(url, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) });
  if (!res.ok) throw new ApiError(await errorMessage(res));
  const href = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = href;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(href), 10_000);
}

/** Downloads the PDF report (Arabic or English) and saves it in the browser. */
export async function downloadReport(req: AnalyzeRequest, lang: 'ar' | 'en'): Promise<void> {
  const res = await fetch('/api/report', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ ...req, lang, trendDays: 180 }),
  });
  if (!res.ok) throw new ApiError(await errorMessage(res));
  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = `farmsat-report-${lang}.pdf`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/** Every file of the analysis in one zip: GeoTIFFs for QGIS, pictures, the report and a CSV. */
export async function downloadExport(req: AnalyzeRequest): Promise<void> {
  const res = await fetch('/api/export', {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(req),
  });
  if (!res.ok) throw new ApiError(await errorMessage(res));
  const name = /filename="?([^";]+)"?/.exec(res.headers.get('content-disposition') ?? '')?.[1] ?? 'farmsat-export.zip';
  const url = URL.createObjectURL(await res.blob());
  const a = document.createElement('a');
  a.href = url;
  a.download = name;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

async function errorMessage(res: Response): Promise<string> {
  try {
    const body = await res.json();
    return body.message ?? body.detail ?? `HTTP ${res.status}`;
  } catch {
    return `HTTP ${res.status}`;
  }
}

async function post<T>(url: string, req: unknown, signal?: AbortSignal): Promise<T> {
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(req),
    signal,
  });
  if (!res.ok) throw new ApiError(await errorMessage(res));
  return res.json();
}
