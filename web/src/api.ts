import type { AnalyzeRequest, AnalyzeResponse, Trend } from './types';

export class ApiError extends Error {}

export async function analyze(req: AnalyzeRequest, signal?: AbortSignal): Promise<AnalyzeResponse> {
  return post<AnalyzeResponse>('/api/analyze', req, signal);
}

export async function trend(req: AnalyzeRequest, signal?: AbortSignal): Promise<Trend> {
  return (await post<{ trend: Trend }>('/api/trend', req, signal)).trend;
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
