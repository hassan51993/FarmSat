import type { AnalyzeRequest, AnalyzeResponse } from './types';

export class ApiError extends Error {}

export async function analyze(req: AnalyzeRequest, signal?: AbortSignal): Promise<AnalyzeResponse> {
  const res = await fetch('/api/analyze', {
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
