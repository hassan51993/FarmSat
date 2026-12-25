import { useState } from 'react';
import { places as fetchPlaces, type Place } from './api';
import type { Dict, Lang } from './i18n';

/** Type a town or village, pick it, and the map moves there so the field can be drawn. */
export default function PlaceSearch({ t, lang, onPick }: { t: Dict; lang: Lang; onPick: (p: Place) => void }) {
  const [q, setQ] = useState('');
  const [found, setFound] = useState<Place[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [picked, setPicked] = useState(false);

  async function search(e: React.FormEvent) {
    e.preventDefault();
    if (q.trim().length < 2) return;
    setBusy(true); setError(null); setPicked(false);
    try { setFound(await fetchPlaces(q.trim(), lang)); }
    catch (err) { setFound(null); setError(err instanceof Error ? err.message : String(err)); }
    finally { setBusy(false); }
  }

  return (
    <form className="place" onSubmit={search} data-testid="place-search">
      <label>
        {t.placeLabel}
        <span className="place-row">
          <input data-testid="place-q" value={q} onChange={(e) => setQ(e.target.value)} />
          <button type="submit" data-testid="place-go" disabled={busy || q.trim().length < 2}>{t.placeButton}</button>
        </span>
      </label>
      {error && <p className="error">{error}</p>}
      {found && found.length === 0 && <p className="hint" data-testid="place-none">{t.placeNone}</p>}
      {found && found.length > 0 && !picked && (
        <ul className="place-list" data-testid="place-list">
          {found.map((p) => (
            <li key={`${p.lat},${p.lon},${p.name}`}>
              <button type="button" className="link" onClick={() => { setPicked(true); onPick(p); }}>
                {[p.name, p.region, p.country].filter(Boolean).join(lang === 'ar' ? '، ' : ', ')}
              </button>
            </li>
          ))}
        </ul>
      )}
      {picked && <p className="hint" data-testid="place-hint">{t.placeHint}</p>}
    </form>
  );
}
