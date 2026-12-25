import type { Dict, Lang } from './i18n';
import { pct } from './format';
import type { Zones } from './types';

/** The field in three zones: plain lines for everyone, and each zone's share and area. */
export default function ZonesCard({ data, t, lang }: { data: Zones; t: Dict; lang: Lang }) {
  const ar = lang === 'ar';
  return (
    <div className="zones" data-testid="zones">
      <h3>{t.zonesTitle}</h3>
      <ul data-testid="zones-lines">{(ar ? data.linesAr : data.linesEn).map((l) => <li key={l}>{l}</li>)}</ul>
      <div className="zone-rows">
        {data.zones.map((z) => (
          <div key={z.id} className="zone-row" data-testid={`zone-${z.key}`}>
            <span className="swatch" style={{ background: z.color }} />
            <span>{ar ? z.labelAr : z.labelEn}</span>
            <span dir="ltr">{pct(z.share)}</span>
            <span>{t.zonesArea(z.areaHectares, z.feddans)}</span>
          </div>
        ))}
      </div>
    </div>
  );
}
