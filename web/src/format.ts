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

/** Reads a start view from a URL hash like `#16/30.4071/30.3908` (zoom/lat/lon). */
export function parseViewHash(hash: string): { zoom: number; lat: number; lon: number } | null {
  const m = /^#?(\d{1,2})\/(-?\d+(?:\.\d+)?)\/(-?\d+(?:\.\d+)?)$/.exec(hash.trim());
  if (!m) return null;
  const zoom = Number(m[1]), lat = Number(m[2]), lon = Number(m[3]);
  if (zoom < 1 || zoom > 19 || Math.abs(lat) > 90 || Math.abs(lon) > 180) return null;
  return { zoom, lat, lon };
}
