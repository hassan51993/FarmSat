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

/** The letter of the coarse field map under a point, or null when the point is outside the picture. */
export function cellAt(
  cells: { width: number; height: number; cells: string },
  b: { west: number; south: number; east: number; north: number },
  lat: number,
  lon: number,
): string | null {
  if (lat < b.south || lat > b.north || lon < b.west || lon > b.east) return null;
  const x = Math.min(cells.width - 1, Math.floor(((lon - b.west) / (b.east - b.west)) * cells.width));
  const y = Math.min(cells.height - 1, Math.floor(((b.north - lat) / (b.north - b.south)) * cells.height));
  return cells.cells[y * cells.width + x] ?? null;
}

const LIGHT_RANK: Record<string, number> = { red: 0, grey: 1, yellow: 1, green: 2 };

/** Compares this visit with the last one: 'same' image, 'better', 'worse' or 'equal'. */
export function sinceLast(
  last: { imageDate: string; light: string; healthy: number },
  now: { imageDate: string; light: string; healthy: number },
): 'same' | 'better' | 'worse' | 'equal' {
  if (last.imageDate === now.imageDate) return 'same';
  const d = (LIGHT_RANK[now.light] ?? 1) - (LIGHT_RANK[last.light] ?? 1);
  if (d !== 0) return d > 0 ? 'better' : 'worse';
  if (Math.abs(now.healthy - last.healthy) >= 0.08) return now.healthy > last.healthy ? 'better' : 'worse';
  return 'equal';
}
