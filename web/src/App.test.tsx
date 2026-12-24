import { afterEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import App from './App';
import type { AnalyzeResponse } from './types';

const png = 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';

const response: AnalyzeResponse = {
  report: {
    tool: 'FarmSat', version: '0.1.0', disclaimer: 'wip', attribution: 'Contains modified Copernicus Sentinel data 2026',
    field: { name: 'field', areaHectares: 24.6 },
    scene: { id: 'S2B_36RTU_20261221_0_L2A', datetime: '2026-12-21T08:51:53Z', platform: 'sentinel-2b', sceneCloudCover: 19.8, source: 'aws-bucket' },
    fieldCloudFraction: 0, validFraction: 1,
    ndvi: { mean: 0.62, median: 0.7, min: 0.1, max: 0.9, p10: 0.3, p90: 0.85 },
    savi: { mean: 0.45, median: 0.5, min: 0.05, max: 0.7, p10: 0.2, p90: 0.6 },
    classes: [
      { key: 'bare', labelAr: 'رمل أو تربة مكشوفة', labelEn: 'Bare', share: 0.1, color: '#b35806' },
      { key: 'healthy', labelAr: 'زرع كويس', labelEn: 'Healthy', share: 0.9, color: '#1a9850' },
    ],
    summary: { status: 'good', headlineAr: 'حالة الزرع كويسة.', headlineEn: 'Vegetation looks healthy.', detailsAr: ['الزرع مغطي حوالي 90% من الأرض.'], detailsEn: [] },
    imageBounds: { west: 30.387, south: 30.404, east: 30.394, north: 30.41 },
    image: { width: 60, height: 60 },
    warnings: [],
    legend: [{ value: 0, color: '#a50026' }, { value: 0.8, color: '#006837' }],
  },
  field: { type: 'Polygon', coordinates: [[[30.387, 30.404], [30.394, 30.404], [30.394, 30.41], [30.387, 30.404]]] },
  images: { trueColor: png, ndvi: png, savi: png },
};

afterEach(() => { cleanup(); vi.restoreAllMocks(); });

describe('map flow', () => {
  it('sends the coordinates, then shows the summary and the NDVI overlay on the map', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(response), { status: 200 }));
    render(<App />);

    expect(screen.getByTestId('wip').textContent).toContain('Work in progress');
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: '30.4071, 30.3908' } });
    fireEvent.change(screen.getByTestId('radius'), { target: { value: '280' } });
    fireEvent.click(screen.getByTestId('analyze'));

    await waitFor(() => expect(screen.getByTestId('summary').textContent).toBe('حالة الزرع كويسة.'));
    const body = JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string);
    expect(body).toMatchObject({ lat: 30.4071, lon: 30.3908, radiusMeters: 280 });

    const overlay = document.querySelector('img.farmsat-overlay') as HTMLImageElement;
    expect(overlay).not.toBeNull();
    expect(overlay.src).toBe(png);
    expect(screen.getByTestId('date').textContent).toBe('2026-12-21');

    fireEvent.click(screen.getByTestId('layer-trueColor'));
    await waitFor(() => expect(document.querySelectorAll('img.farmsat-overlay').length).toBe(1));
  });

  it('shows the server message when no image is found', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ message: 'No Sentinel-2 image found' }), { status: 404 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('error').textContent).toContain('No Sentinel-2 image found'));
  });

  it('keeps the analyze button off until the field is valid', () => {
    render(<App />);
    expect((screen.getByTestId('analyze') as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: 'not a point' } });
    expect((screen.getByTestId('analyze') as HTMLButtonElement).disabled).toBe(true);
  });
});
