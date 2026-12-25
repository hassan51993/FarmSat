import type { AnalyzeRequest, AnalyzeResponse, Trend } from './types';

export class ApiError extends Error {}

export async function analyze(req: AnalyzeRequest, signal?: AbortSignal): Promise<AnalyzeResponse> {
  return post<AnalyzeResponse>('/api/analyze', req, signal);
}

export async function trend(req: AnalyzeRequest, signal?: AbortSignal): Promise<Trend> {
  return (await post<{ trend: Trend }>('/api/trend', req, signal)).trend;
}

async function post<T>(url: string, req: unknown, signal?: AbortSignal): Promise<T> {
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(req),
    signal,
  });
  if (!res.ok) {
    let message = `HTTP ${res.status}`;
    try {
      const body = await res.json();
      message = body.message ?? body.detail ?? message;
    } catch {
      /* keep status text */
    }
    throw new ApiError(message);
  }
  return res.json();
}
