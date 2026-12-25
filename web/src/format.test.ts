import { describe, expect, it } from 'vitest';
import { cellAt, parseLatLon, parseViewHash, pct, sinceLast } from './format';

describe('parseLatLon', () => {
  it('reads "lat, lon"', () => expect(parseLatLon('30.4071, 30.3908')).toEqual([30.4071, 30.3908]));
  it('reads space separated', () => expect(parseLatLon('30.4 30.39')).toEqual([30.4, 30.39]));
  it('rejects junk and out of range', () => {
    expect(parseLatLon('abc')).toBeNull();
    expect(parseLatLon('95, 30')).toBeNull();
    expect(parseLatLon('30')).toBeNull();
  });
  it('formats percentages', () => expect(pct(0.236)).toBe('24%'));
});

describe('parseViewHash', () => {
  it('reads zoom/lat/lon', () => {
    expect(parseViewHash('#16/30.4071/30.3908')).toEqual({ zoom: 16, lat: 30.4071, lon: 30.3908 });
  });
  it('ignores anything else', () => {
    expect(parseViewHash('')).toBeNull();
    expect(parseViewHash('#30/1/1')).toBeNull();
    expect(parseViewHash('#abc')).toBeNull();
  });
});

describe('cellAt', () => {
  const cells = { width: 2, height: 2, cells: 'hw.b' };
  const b = { west: 30, south: 30, east: 31, north: 31 };
  it('reads the letter under a point, rows from the north', () => {
    expect(cellAt(cells, b, 30.9, 30.1)).toBe('h');
    expect(cellAt(cells, b, 30.9, 30.9)).toBe('w');
    expect(cellAt(cells, b, 30.1, 30.1)).toBe('.');
    expect(cellAt(cells, b, 30.1, 30.9)).toBe('b');
  });
  it('is null outside the picture', () => {
    expect(cellAt(cells, b, 29.9, 30.5)).toBeNull();
  });
});

describe('sinceLast', () => {
  const last = { imageDate: '2026-12-01', light: 'yellow', healthy: 0.6 };
  it('knows the same image', () => expect(sinceLast(last, { ...last })).toBe('same'));
  it('goes by the light first', () => {
    expect(sinceLast(last, { imageDate: '2026-12-21', light: 'green', healthy: 0.6 })).toBe('better');
    expect(sinceLast(last, { imageDate: '2026-12-21', light: 'red', healthy: 0.6 })).toBe('worse');
  });
  it('then by the share of good crop', () => {
    expect(sinceLast(last, { imageDate: '2026-12-21', light: 'yellow', healthy: 0.7 })).toBe('better');
    expect(sinceLast(last, { imageDate: '2026-12-21', light: 'yellow', healthy: 0.62 })).toBe('equal');
  });
});
