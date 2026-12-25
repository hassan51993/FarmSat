import type { AnalyzeRequest, Light } from './types';

/** A field the owner saved on this phone or computer, with what it looked like the last time. Nothing leaves the device. */
export type SavedField = {
  id: string;
  name: string;
  req: { lat: number; lon: number; radiusMeters: number } | { geometry: { type: 'Polygon'; coordinates: number[][][] } };
  /** What grows there and when it was planted, if the owner said. */
  crop?: string;
  planted?: string;
  last?: { imageDate: string; light: Light; healthy: number; checked: string };
};

const KEY = 'farmsat.fields';

export function loadFields(): SavedField[] {
  try {
    const raw = window.localStorage.getItem(KEY);
    const list = raw ? (JSON.parse(raw) as SavedField[]) : [];
    return Array.isArray(list) ? list : [];
  } catch {
    return [];
  }
}

export function storeFields(list: SavedField[]) {
  try {
    window.localStorage.setItem(KEY, JSON.stringify(list));
  } catch {
    /* storage may be off */
  }
}

/** The field part of a request only, so saved fields can be matched whatever the other settings were. */
export function fieldOf(req: AnalyzeRequest): SavedField['req'] {
  return 'geometry' in req ? { geometry: req.geometry } : { lat: req.lat, lon: req.lon, radiusMeters: req.radiusMeters };
}

export function sameField(a: SavedField['req'], b: SavedField['req']): boolean {
  if ('geometry' in a && 'geometry' in b) return JSON.stringify(a.geometry.coordinates) === JSON.stringify(b.geometry.coordinates);
  if ('lat' in a && 'lat' in b) return Math.abs(a.lat - b.lat) < 1e-5 && Math.abs(a.lon - b.lon) < 1e-5 && a.radiusMeters === b.radiusMeters;
  return false;
}

export function newId(): string {
  return Math.random().toString(36).slice(2, 10);
}
