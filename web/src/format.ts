export const pct = (share: number) => `${Math.round(share * 100)}%`;
export const num = (v: number) => v.toFixed(2);

/** "30.4071, 30.3908" or "30.4071 30.3908" -> [lat, lon]. */
export function parseLatLon(text: string): [number, number] | null {
  const parts = text.split(/[,\s]+/).filter(Boolean).map(Number);
  if (parts.length !== 2 || parts.some((n) => Number.isNaN(n))) return null;
  const [lat, lon] = parts;
  if (lat < -90 || lat > 90 || lon < -180 || lon > 180) return null;
  return [lat, lon];
}
