import { describe, expect, it } from 'vitest';
import { parseLatLon, pct } from './format';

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
