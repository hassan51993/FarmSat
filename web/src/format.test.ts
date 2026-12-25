import { describe, expect, it } from 'vitest';
import { parseLatLon, parseViewHash, pct } from './format';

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
