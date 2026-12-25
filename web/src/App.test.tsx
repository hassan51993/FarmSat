import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import App from './App';
import * as api from './api';

// The weather comes in on its own after every analysis; it is stubbed here so the fetch mocks stay in order.
vi.mock('./api', async (importOriginal) => ({ ...(await importOriginal<typeof import('./api')>()), weather: vi.fn() }));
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

afterEach(() => { cleanup(); vi.restoreAllMocks(); localStorage.clear(); });
// Most tests here are about the expert view; the simple view has its own tests at the end.
beforeEach(() => {
  localStorage.setItem('farmsat.view', 'expert');
  vi.mocked(api.weather).mockRejectedValue(new Error('offline'));
});

const trendResponse = {
  trend: {
    attribution: 'Demo data', field: { name: 'field', areaHectares: 24.6 }, from: '2026-06-27', to: '2026-12-24', source: 'demo',
    scenesFound: 4, scenesSkippedForCloud: 1,
    points: [
      { date: '2026-11-24', sceneId: 'A', ndviMedian: 0.6, ndviMean: 0.6, ndviP10: 0.5, ndviP90: 0.7, saviMedian: 0.4, lowShare: 0.02, validFraction: 1, fieldCloudFraction: 0 },
      { date: '2026-12-04', sceneId: 'B', ndviMedian: 0.7, ndviMean: 0.7, ndviP10: 0.6, ndviP90: 0.8, saviMedian: 0.45, lowShare: 0.01, validFraction: 1, fieldCloudFraction: 0 },
      { date: '2026-12-24', sceneId: 'C', ndviMedian: 0.72, ndviMean: 0.7, ndviP10: 0.2, ndviP90: 0.8, saviMedian: 0.45, lowShare: 0.14, validFraction: 1, fieldCloudFraction: 0 },
    ],
    alerts: [{ kind: 'low-area-up', severity: 'warning', date: '2026-12-24', messageAr: 'الجزء الضعيف زاد', messageEn: 'The weak part grew', value: 0.13 }],
    warnings: [],
  },
};

describe('map flow', () => {
  it('sends the coordinates, then shows the summary and the NDVI overlay on the map', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(response), { status: 200 }));
    localStorage.setItem('farmsat.lang', 'ar');
    render(<App />);

    expect(screen.getByTestId('wip').textContent).toContain('Work in progress');
    expect(document.documentElement.dir).toBe('rtl');
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: '30.4071, 30.3908' } });
    fireEvent.change(screen.getByTestId('radius'), { target: { value: '280' } });
    fireEvent.click(screen.getByTestId('analyze'));

    await waitFor(() => expect(screen.getByTestId('summary').textContent).toBe('حالة الزرع كويسة.'));
    const body = JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string);
    expect(body).toMatchObject({ lat: 30.4071, lon: 30.3908, radiusMeters: 280 });

    await waitFor(() => expect(document.querySelector('img.farmsat-overlay')).not.toBeNull());
    const overlay = document.querySelector('img.farmsat-overlay') as HTMLImageElement;
    expect(overlay.src).toBe(png);
    expect(screen.getByTestId('date').textContent).toBe('2026-12-21');

    fireEvent.click(screen.getByTestId('layer-trueColor'));
    await waitFor(() => expect(document.querySelectorAll('img.farmsat-overlay').length).toBe(1));
    // No SWIR band in this response, so no moisture layer.
    expect(screen.queryByTestId('layer-ndmi')).toBeNull();
  });

  it('switches the trend to moisture when the points carry NDMI', async () => {
    const wet = { trend: { ...trendResponse.trend, alerts: [], points: trendResponse.trend.points.map((p, i) => ({ ...p, ndmiMedian: 0.3 - i * 0.1, ndmiP10: 0.1, ndmiP90: 0.4 })) } };
    vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(wet), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('trend')).toBeTruthy());
    fireEvent.click(screen.getByTestId('trend'));
    await waitFor(() => expect(screen.getByTestId('metric-ndmi')).toBeTruthy());
    fireEvent.click(screen.getByTestId('metric-ndmi'));
    expect(screen.getByTestId('trend-chart-ndmi').textContent).toContain('wet');
    expect(screen.queryByTestId('trend-chart-ndvi')).toBeNull();
  });

  it('compares two dates, starting 90 days before the image, and shows the change on the map', async () => {
    const compareResponse = {
      field: response.field,
      before: { report: { ...response.report, scene: { ...response.report.scene, datetime: '2026-09-17T08:51:00Z' }, ndvi: { ...response.report.ndvi, mean: 0.09 } }, images: { trueColor: png, ndvi: png } },
      after: { report: response.report, images: { trueColor: png, ndvi: png } },
      change: { meanChange: 0.43, improvedShare: 0.7, declinedShare: 0, threshold: 0.1, validFraction: 1 },
      headlineAr: 'الزرع اتحسن', headlineEn: 'Vegetation grew on 70% of the field',
      changeImage: png,
      changeLegend: [{ value: -0.4, color: '#b2182b' }, { value: -0.05, color: '#f7f7f7' }, { value: 0.05, color: '#f7f7f7' }, { value: 0.4, color: '#2166ac' }],
      warnings: [],
    };
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(compareResponse), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('compare')).toBeTruthy());
    expect((screen.getByTestId('compare-after-date') as HTMLInputElement).value).toBe('2026-12-21');
    expect((screen.getByTestId('compare-before-date') as HTMLInputElement).value).toBe('2026-09-22');
    expect(screen.queryByTestId('layer-change')).toBeNull();

    fireEvent.click(screen.getByTestId('compare'));
    await waitFor(() => expect(screen.getByTestId('compare-result')).toBeTruthy());
    expect(fetchMock.mock.calls[1][0]).toBe('/api/compare');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toMatchObject({ lat: 30.4071, before: '2026-09-22', after: '2026-12-21' });
    expect(screen.getByTestId('compare-headline').textContent).toContain('70%');
    expect(screen.getByTestId('compare-before').textContent).toContain('2026-09-17');
    expect(screen.getByTestId('layer-change').className).toBe('on');
    expect(screen.getAllByTestId('legend').every((l) => l.textContent!.includes('no change'))).toBe(true);
  });

  it('analyzes several fields from the sample file, ranks them, and opens one', async () => {
    const sample = { type: 'FeatureCollection', features: [
      { type: 'Feature', properties: { name: 'North' }, geometry: response.field },
      { type: 'Feature', properties: { name: 'South' }, geometry: response.field },
    ] };
    const weakReport = { ...response.report, summary: { ...response.report.summary, status: 'weak', headlineEn: 'Vegetation is weak.' } };
    const fieldsResponse = {
      headlineAr: 'أرض محتاجة', headlineEn: '1 of 2 fields need a look, starting with "South".', totalAreaHectares: 49.2, needAttention: 1,
      fields: [
        { rank: 1, name: 'South', areaHectares: 24.6, field: response.field, error: null, report: weakReport, images: { ndvi: png } },
        { rank: 2, name: 'North', areaHectares: 24.6, field: response.field, error: null, report: response.report, images: { ndvi: png } },
      ],
    };
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(sample), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(fieldsResponse), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('tab-fields'));
    fireEvent.click(screen.getByTestId('fields-sample'));
    await waitFor(() => expect(screen.getByTestId('fields-count').textContent).toContain('2 fields'));
    fireEvent.click(screen.getByTestId('fields-analyze'));
    await waitFor(() => expect(screen.getByTestId('fields-result')).toBeTruthy());

    expect(fetchMock.mock.calls[1][0]).toBe('/api/fields');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string).geoJson.features).toHaveLength(2);
    expect(screen.getByTestId('fields-headline').textContent).toContain('South');
    expect(screen.getByTestId('fields-row-1').textContent).toContain('Weak');
    await waitFor(() => expect(document.querySelectorAll('img.farmsat-overlay')).toHaveLength(2));

    fireEvent.click(screen.getByTestId('fields-row-1'));
    expect(screen.getByTestId('fields-detail').textContent).toContain('Vegetation is weak.');
  });

  it('shows open water over time and its alert', async () => {
    const water = { trend: { ...trendResponse.trend,
      alerts: [{ kind: 'water-up', severity: 'warning', date: '2026-12-24', messageAr: 'الميه زادت', messageEn: 'Open water on the field grew', value: 0.08 }],
      points: trendResponse.trend.points.map((p, i) => ({ ...p, waterShare: i === 2 ? 0.09 : 0.01 })) } };
    vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(water), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('trend')).toBeTruthy());
    fireEvent.click(screen.getByTestId('trend'));
    await waitFor(() => expect(screen.getByTestId('metric-water')).toBeTruthy());
    expect(screen.queryByTestId('metric-ndmi')).toBeNull();
    expect(screen.getByTestId('alert-water-up').textContent).toContain('grew');
    fireEvent.click(screen.getByTestId('metric-water'));
    const chart = screen.getByTestId('trend-chart-water');
    expect(chart.textContent).toContain('a lot');
    expect(chart.textContent).toContain('9%');
    expect(screen.getAllByTestId('trend-alert-dot')).toHaveLength(1);
  });

  it('shows the experimental radar trend and its layer', async () => {
    const radar = {
      radar: {
        experimental: 'Experimental. Radar sees through cloud.', experimentalAr: 'تجريبي.', source: 'demo', orbitState: 'ascending', relativeOrbit: 58,
        passesFound: 12, warnings: [], attribution: 'Demo data',
        imageBounds: response.report.imageBounds,
        legend: [{ value: -26, color: '#1e1e1e' }, { value: -12, color: '#289646' }],
        points: [
          { date: '2026-12-12', sceneId: 'A', vvDb: -12.7, vhDb: -21.1, vhMinusVvDb: -8.4, validFraction: 1 },
          { date: '2026-12-24', sceneId: 'B', vvDb: -11.8, vhDb: -19.3, vhMinusVvDb: -7.5, validFraction: 1 },
        ],
      },
      image: png,
    };
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(radar), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('radar')).toBeTruthy());
    expect(screen.queryByTestId('layer-radar')).toBeNull();
    fireEvent.click(screen.getByTestId('radar'));
    await waitFor(() => expect(screen.getByTestId('radar-result')).toBeTruthy());
    expect(fetchMock.mock.calls[1][0]).toBe('/api/radar');
    expect(screen.getByTestId('radar-result').textContent).toContain('Experimental');
    expect(screen.getByTestId('radar-table').textContent).toContain('-19.3');
    expect(screen.getByTestId('layer-radar').className).toBe('on');
  });

  it('offers the moisture (NDMI) layer when the image has it', async () => {
    const withNdmi = {
      ...response,
      report: { ...response.report, ndmi: { mean: 0.31, median: 0.35, min: -0.1, max: 0.5, p10: 0.0, p90: 0.45 },
        moistureLegend: [{ value: -0.4, color: '#8c510a' }, { value: 0, color: '#f6e8c3' }, { value: 0.5, color: '#01665e' }] },
      images: { ...response.images, ndmi: png },
    };
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(withNdmi), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('layer-ndmi')).toBeTruthy());
    fireEvent.click(screen.getByTestId('layer-ndmi'));
    expect(screen.getByTestId('legend').textContent).toContain('wet');
    expect(screen.getByTestId('ndmi').textContent).toBe('0.31');
  });

  it('offers the open water (NDWI) layer and its share when the image has a green band', async () => {
    const withNdwi = {
      ...response,
      report: { ...response.report, ndwi: { mean: -0.5, median: -0.55, min: -0.7, max: 0.5, p10: -0.65, p90: 0.1 }, waterShare: 0.04,
        waterLegend: [{ value: -0.6, color: '#ece6d6' }, { value: 0, color: '#deebf7' }, { value: 0.5, color: '#084594' }] },
      images: { ...response.images, ndwi: png },
    };
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(withNdwi), { status: 200 }));
    render(<App />);
    expect(screen.queryByTestId('layer-ndwi')).toBeNull();
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('layer-ndwi')).toBeTruthy());
    fireEvent.click(screen.getByTestId('layer-ndwi'));
    expect(screen.getByTestId('legend').textContent).toContain('water');
    expect(screen.getByTestId('water').textContent).toBe('4%');
  });

  it('speaks English by default, switches to Arabic, and shows the trend with its alert', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(trendResponse), { status: 200 }));
    render(<App />);
    expect(screen.getByTestId('analyze').textContent).toBe('Analyze the field');
    expect(document.documentElement.dir).toBe('ltr');

    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('summary').textContent).toBe('Vegetation looks healthy.'));

    fireEvent.click(screen.getByTestId('trend'));
    await waitFor(() => expect(screen.getByTestId('trend-chart-ndvi')).toBeTruthy());
    expect((fetchMock.mock.calls[1][0] as string)).toBe('/api/trend');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toMatchObject({ lat: 30.4071, days: 180 });
    expect(screen.getByTestId('alert-low-area-up').textContent).toContain('The weak part grew');
    expect(document.querySelectorAll('[data-testid="trend-alert-dot"]').length).toBe(1);
    expect(screen.getByTestId('trend-table').querySelectorAll('tbody tr').length).toBe(3);
    // These points carry no moisture, so there is no NDVI/NDMI switch.
    expect(screen.queryByTestId('metric-ndmi')).toBeNull();

    fireEvent.click(screen.getByTestId('lang'));
    expect(screen.getByTestId('summary').textContent).toBe('حالة الزرع كويسة.');
    expect(screen.getByTestId('alert-low-area-up').textContent).toContain('الجزء الضعيف زاد');
    expect(document.documentElement.dir).toBe('rtl');
    expect(localStorage.getItem('farmsat.lang')).toBe('ar');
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

describe('simple view for land owners', () => {
  const plain = {
    light: 'yellow', titleAr: 'محتاج متابعة', titleEn: 'Keep an eye on it',
    doAr: ['انزل بص على الناحية القبلي من الأرض: الزرع هناك أضعف من الباقي.'], doEn: ['Go and look at the south side of the field: the crop there is weaker than the rest.'],
    spotAr: 'الناحية القبلي', spotEn: 'south side', imageAgeDays: 4,
    noteAr: 'ده تلميح من صور القمر الصناعي، مش رأي مهندس زراعي.', noteEn: 'This is a hint from satellite images, not an agronomist\'s advice.',
  };
  const simpleResponse = { ...response, report: { ...response.report, plain }, cells: { width: 2, height: 2, cells: 'hw.b' } };
  beforeEach(() => localStorage.setItem('farmsat.view', 'simple'));

  it('is the default, shows a traffic light and what to do, and hides the index names', async () => {
    localStorage.removeItem('farmsat.view');
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(simpleResponse), { status: 200 }));
    render(<App />);
    expect(screen.queryByTestId('tab-fields')).toBeNull();
    expect(screen.queryByTestId('demo')).toBeNull();
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('verdict')).toBeTruthy());
    expect(screen.getByTestId('verdict').getAttribute('data-light')).toBe('yellow');
    expect(screen.getByTestId('verdict-title').textContent).toBe('Keep an eye on it');
    expect(screen.getByTestId('todo').textContent).toContain('south side');
    expect(screen.queryByTestId('layer-ndvi')).toBeNull();
    expect(screen.queryByTestId('radar')).toBeNull();
    expect(screen.getByTestId('result').textContent).not.toContain('NDVI');
    await waitFor(() => expect(document.querySelector('img.farmsat-overlay')).not.toBeNull());
  });

  it('switches to the expert view and back', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(simpleResponse), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('view'));
    expect(screen.getByTestId('tab-fields')).toBeTruthy();
    expect(localStorage.getItem('farmsat.view')).toBe('expert');
    fireEvent.click(screen.getByTestId('view'));
    expect(screen.queryByTestId('tab-fields')).toBeNull();
  });

  it('speaks plain Arabic in the verdict', async () => {
    localStorage.setItem('farmsat.lang', 'ar');
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(simpleResponse), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('verdict-title').textContent).toBe('محتاج متابعة'));
    expect(screen.getByTestId('todo').textContent).toContain('الناحية القبلي');
    expect(screen.getByTestId('verdict').textContent).toContain('مش رأي مهندس زراعي');
  });

  it('saves a field on the device, and says what changed on the next visit', async () => {
    const later = { ...simpleResponse, report: { ...simpleResponse.report,
      scene: { ...response.report.scene, datetime: '2026-12-26T08:51:53Z' },
      plain: { ...plain, light: 'green', titleEn: 'The field looks fine' },
      classes: [{ key: 'healthy', labelAr: '', labelEn: 'Healthy', share: 0.97, color: '#1a9850' }] } };
    vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(simpleResponse), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(later), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('save-field')).toBeTruthy());
    fireEvent.change(screen.getByTestId('save-name'), { target: { value: 'North pivot' } });
    fireEvent.click(screen.getByTestId('save-field'));
    expect(screen.getByTestId('save-msg').textContent).toContain('this device');
    const stored = JSON.parse(localStorage.getItem('farmsat.fields')!);
    expect(stored).toHaveLength(1);
    expect(stored[0]).toMatchObject({ name: 'North pivot', req: { lat: 30.4071, lon: 30.3908, radiusMeters: 280 }, last: { light: 'yellow', imageDate: '2026-12-21' } });

    fireEvent.click(screen.getByText('North pivot'));
    await waitFor(() => expect(screen.getByTestId('since')).toBeTruthy());
    expect(screen.getByTestId('since').textContent).toContain('Better than your last visit');
    expect(screen.getByTestId('since').textContent).toContain('90%');
    expect(screen.getByTestId('since').textContent).toContain('97%');
    expect(JSON.parse(localStorage.getItem('farmsat.fields')!)[0].last.light).toBe('green');
  });

  it('fills the coordinates from the phone location', async () => {
    const getCurrentPosition = vi.fn((ok: PositionCallback) => ok({ coords: { latitude: 30.123456, longitude: 31.654321 } } as GeolocationPosition));
    Object.defineProperty(navigator, 'geolocation', { value: { getCurrentPosition }, configurable: true });
    render(<App />);
    fireEvent.click(screen.getByTestId('gps'));
    expect((screen.getByTestId('latlon') as HTMLInputElement).value).toBe('30.12346, 31.65432');
  });

  it('says so when the location is not allowed', async () => {
    const getCurrentPosition = vi.fn((_ok: PositionCallback, err: PositionErrorCallback) => err({ code: 1 } as GeolocationPositionError));
    Object.defineProperty(navigator, 'geolocation', { value: { getCurrentPosition }, configurable: true });
    render(<App />);
    fireEvent.click(screen.getByTestId('gps'));
    expect(screen.getByTestId('gps-error').textContent).toContain('location');
  });
});

describe('weather at the field', () => {
  const week = {
    lat: 30.4, lon: 30.39, source: 'demo', attribution: 'Weather data by Open-Meteo.com (CC BY 4.0)',
    days: [
      { date: '2026-12-25', tMaxC: 22, tMinC: 10, rainMm: 0, et0Mm: 3.2, windMaxKmh: 15, forecast: false },
      { date: '2026-12-26', tMaxC: 39, tMinC: 14, rainMm: 7.8, et0Mm: 6.2, windMaxKmh: 51, forecast: true },
    ],
    outlook: {
      rainPast7Mm: 0, rainNext7Mm: 7.8, et0Next7PerDayMm: 6.2, waterM3PerFeddanPerDay: 26, waterM3PerHectarePerDay: 62,
      heatDays: ['2026-12-26'], coldDays: [], windyDays: ['2026-12-26'],
      linesAr: ['متوقع مطر حوالي 7.8 مم الأسبوع الجاي.'], linesEn: ['About 7.8 mm of rain is forecast this week.'],
    },
  };

  it('shows the week in plain words in the simple view, and a table in the expert view', async () => {
    vi.mocked(api.weather).mockResolvedValue(week);
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(response), { status: 200 }));
    localStorage.setItem('farmsat.view', 'simple');
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('weather')).toBeTruthy());
    expect(screen.getByTestId('weather-lines').textContent).toContain('7.8 mm of rain');
    expect(screen.queryByTestId('weather-table')).toBeNull();
    expect(vi.mocked(api.weather).mock.calls[0][0]).toMatchObject({ lat: 30.4071, lon: 30.3908, radiusMeters: 280 });

    fireEvent.click(screen.getByTestId('view'));
    expect(screen.getByTestId('weather-table').textContent).toContain('39°');
  });

  it('keeps the result when the weather cannot be fetched', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(response), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('weather-error')).toBeTruthy());
    expect(screen.getByTestId('summary')).toBeTruthy();
  });
});

describe('management zones', () => {
  const zones = {
    uniform: false, lowThreshold: 0.3, highThreshold: 0.6,
    zones: [
      { id: 1, key: 'weak', labelAr: 'الحتة الضعيفة', labelEn: 'Weak zone', share: 0.25, areaHectares: 6.2, feddans: 14.7, meanNdvi: 0.2, color: '#d73027' },
      { id: 2, key: 'middle', labelAr: 'الحتة المتوسطة', labelEn: 'Middle zone', share: 0.3, areaHectares: 7.4, feddans: 17.6, meanNdvi: 0.45, color: '#fee08b' },
      { id: 3, key: 'strong', labelAr: 'الحتة القوية', labelEn: 'Strong zone', share: 0.45, areaHectares: 11.1, feddans: 26.4, meanNdvi: 0.75, color: '#1a9850' },
    ],
    linesAr: ['قسمنا الأرض 3 حتت حسب قوة الزرع.'], linesEn: ['The field splits into 3 zones by crop strength.'],
  };
  const zoned = { ...response, report: { ...response.report, zones }, images: { ...response.images, zones: png } };

  it('shows the zones on the map and their areas, in both views', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(zoned), { status: 200 }));
    localStorage.setItem('farmsat.view', 'simple');
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('zones-toggle')).toBeTruthy());
    expect(screen.queryByTestId('zones')).toBeNull();
    fireEvent.click(screen.getByTestId('zones-toggle'));
    expect(screen.getByTestId('zones-lines').textContent).toContain('3 zones');
    expect(screen.getByTestId('zone-weak').textContent).toContain('6.2 ha (14.7 feddan)');
    fireEvent.click(screen.getByTestId('zones-toggle'));
    expect(screen.queryByTestId('zones')).toBeNull();

    fireEvent.click(screen.getByTestId('view'));
    fireEvent.click(screen.getByTestId('layer-zones'));
    expect(screen.getByTestId('zone-strong').textContent).toContain('45%');
  });
});

describe('export', () => {
  it('downloads every file in one zip from the expert view', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(response), { status: 200 }))
      .mockResolvedValueOnce(new Response('PK', { status: 200, headers: { 'content-disposition': 'attachment; filename=farmsat-2026-12-21.zip' } }));
    const createObjectURL = vi.fn(() => 'blob:zip');
    Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() });
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});
    render(<App />);
    fireEvent.click(screen.getByTestId('sample'));
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('export')).toBeTruthy());
    fireEvent.click(screen.getByTestId('export'));
    await waitFor(() => expect(click).toHaveBeenCalled());
    expect(fetchMock.mock.calls[1][0]).toBe('/api/export');
    expect((click.mock.instances[0] as unknown as HTMLAnchorElement).download).toBe('farmsat-2026-12-21.zip');
  });
});

describe('offline', () => {
  it('says plainly that a new analysis needs the internet', async () => {
    render(<App />);
    expect(screen.queryByTestId('offline')).toBeNull();
    fireEvent(window, new Event('offline'));
    await waitFor(() => expect(screen.getByTestId('offline')).toBeTruthy());
    fireEvent(window, new Event('online'));
    await waitFor(() => expect(screen.queryByTestId('offline')).toBeNull());
  });
});

describe('place search', () => {
  it('finds a village by name and moves the map there', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({
      places: [{ name: 'وادي النطرون', region: 'البحيرة', country: 'مصر', lat: 30.41667, lon: 30.33333, kind: 'PPL' }],
    }), { status: 200 }));
    render(<App />);
    fireEvent.change(screen.getByTestId('place-q'), { target: { value: 'وادي النطرون' } });
    fireEvent.click(screen.getByTestId('place-go'));
    await waitFor(() => expect(screen.getByTestId('place-list')).toBeTruthy());
    expect(String(fetchMock.mock.calls[0][0])).toBe('/api/places?q=%D9%88%D8%A7%D8%AF%D9%8A%20%D8%A7%D9%84%D9%86%D8%B7%D8%B1%D9%88%D9%86&lang=en');
    fireEvent.click(screen.getByText('وادي النطرون, البحيرة, مصر'));
    expect(screen.getByTestId('place-hint')).toBeTruthy();
  });

  it('says when nothing is found', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify({ places: [] }), { status: 200 }));
    render(<App />);
    fireEvent.change(screen.getByTestId('place-q'), { target: { value: 'Nowhere' } });
    fireEvent.click(screen.getByTestId('place-go'));
    await waitFor(() => expect(screen.getByTestId('place-none')).toBeTruthy());
  });
});

describe('crop type', () => {
  const assessment = {
    key: 'wheat', nameAr: 'قمح', nameEn: 'Wheat', perennial: false, planted: '2026-09-16', imageDate: '2026-12-21',
    ageDays: 96, stage: 'mid', phaseAr: 'طرد السنابل والتزهير', phaseEn: 'heading and flowering', kc: 1.15,
    expectedLow: 0.55, expectedHigh: 0.86, actual: 0.7, status: 'normal' as const,
    linesAr: ['يوم الصورة كان عمر القمح 96 يوم، في مرحلة طرد السنابل والتزهير.'], linesEn: ['The wheat was 96 days old on the image date, at heading and flowering.'],
    source: 'FAO-56 Table 12', noteAr: 'تقريبي', noteEn: 'approximate',
  };
  const withCrop = { ...response, report: { ...response.report, crop: assessment } };

  it('asks for the planting date of a field crop, sends it, and shows the crop card', async () => {
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(withCrop), { status: 200 }));
    render(<App />);
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: '30.4071, 30.3908' } });
    fireEvent.change(screen.getByTestId('crop'), { target: { value: 'wheat' } });
    expect(screen.getByTestId('planted-needed')).toBeTruthy();
    expect((screen.getByTestId('analyze') as HTMLButtonElement).disabled).toBe(true);
    fireEvent.change(screen.getByTestId('planted'), { target: { value: '2026-09-16' } });
    fireEvent.click(screen.getByTestId('analyze'));

    await waitFor(() => expect(screen.getByTestId('crop-card')).toBeTruthy());
    const body = JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string);
    expect(body).toMatchObject({ crop: 'wheat', planted: '2026-09-16' });
    expect(screen.getByTestId('crop-status').textContent).toBe('normal for its age');
    expect(screen.getByTestId('crop-card').textContent).toContain('NDVI 0.70, normal 0.55 to 0.86');
  });

  it('needs no planting date for a tree crop', () => {
    render(<App />);
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: '30.4071, 30.3908' } });
    fireEvent.change(screen.getByTestId('crop'), { target: { value: 'olive' } });
    expect(screen.queryByTestId('planted')).toBeNull();
    expect((screen.getByTestId('analyze') as HTMLButtonElement).disabled).toBe(false);
  });

  it('keeps the crop with a saved field and sends it again when the field is opened', async () => {
    localStorage.setItem('farmsat.view', 'simple');
    localStorage.setItem('farmsat.fields', JSON.stringify([{ id: 'a', name: 'الدايرة', req: { lat: 30.4071, lon: 30.3908, radiusMeters: 280 }, crop: 'citrus' }]));
    const fetchMock = vi.spyOn(globalThis, 'fetch').mockResolvedValue(new Response(JSON.stringify(withCrop), { status: 200 }));
    render(<App />);
    fireEvent.click(screen.getByTestId('saved-a'));
    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    const body = JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string);
    expect(body).toMatchObject({ crop: 'citrus' });
    expect(body.planted).toBeUndefined();
    expect((screen.getByTestId('crop') as HTMLSelectElement).value).toBe('citrus');
  });

  it('draws the normal range for the crop next to the field in the trend', async () => {
    const trendWith = { trend: { ...trendResponse.trend, expected: [
      { date: '2026-11-24', low: 0.4, high: 0.7, stage: 'development', phaseAr: null, phaseEn: null },
      { date: '2026-12-24', low: 0.55, high: 0.86, stage: 'mid', phaseAr: null, phaseEn: null },
    ] } };
    vi.spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(new Response(JSON.stringify(withCrop), { status: 200 }))
      .mockResolvedValueOnce(new Response(JSON.stringify(trendWith), { status: 200 }));
    render(<App />);
    fireEvent.change(screen.getByTestId('latlon'), { target: { value: '30.4071, 30.3908' } });
    fireEvent.change(screen.getByTestId('crop'), { target: { value: 'wheat' } });
    fireEvent.change(screen.getByTestId('planted'), { target: { value: '2026-09-16' } });
    fireEvent.click(screen.getByTestId('analyze'));
    await waitFor(() => expect(screen.getByTestId('trend')).toBeTruthy());
    fireEvent.click(screen.getByTestId('trend'));
    await waitFor(() => expect(screen.getByTestId('trend-expected')).toBeTruthy());
    expect(screen.getByText(/Normal for the crop: Wheat/)).toBeTruthy();
  });
});
