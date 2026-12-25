import type { Dict, Lang } from './i18n';
import type { WeatherResponse } from './types';

/** The week ahead at the field: plain lines for everyone, and a small table of the days for the expert view. */
export default function WeatherCard({ data, t, lang, table }: { data: WeatherResponse; t: Dict; lang: Lang; table: boolean }) {
  const next = data.days.filter((d) => d.forecast).slice(0, 7);
  const day = (iso: string) => {
    const d = new Date(iso + 'T12:00:00Z');
    return d.toLocaleDateString(lang === 'ar' ? 'ar-EG' : 'en-GB', { weekday: 'short', day: 'numeric', month: 'numeric', timeZone: 'UTC' });
  };
  const n = (v: number | null) => (v == null || Number.isNaN(v) ? '–' : Math.round(v * 10) / 10);
  return (
    <div className="weather" data-testid="weather">
      <h2>{t.weatherTitle}</h2>
      <ul data-testid="weather-lines">{(lang === 'ar' ? data.outlook.linesAr : data.outlook.linesEn).map((l) => <li key={l}>{l}</li>)}</ul>
      {table && (
        <table data-testid="weather-table">
          <thead><tr>{t.weatherCols.map((c) => <th key={c}>{c}</th>)}</tr></thead>
          <tbody>
            {next.map((d) => (
              <tr key={d.date}>
                <td>{day(d.date)}</td>
                <td dir="ltr">{n(d.tMaxC)}°</td>
                <td dir="ltr">{n(d.tMinC)}°</td>
                <td dir="ltr">{n(d.rainMm)} mm</td>
                <td dir="ltr">{n(d.et0Mm)} mm</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <p className="attribution" dir="ltr">{data.attribution}</p>
    </div>
  );
}
