import type { Dict, Lang } from './i18n';
import type { CropAssessment } from './types';

/** Expert view: the field against the normal range for the user's crop at its age, with the numbers behind it. */
export default function CropCard({ data, t, lang }: { data: CropAssessment; t: Dict; lang: Lang }) {
  const two = (x: number) => x.toFixed(2);
  return (
    <div className="crop-card" data-testid="crop-card">
      <h3>
        {t.cropTitle}: {lang === 'ar' ? data.nameAr : data.nameEn}
        {' · '}
        <span className={`status-${data.status}`} data-testid="crop-status">{t.cropStatus[data.status]}</span>
      </h3>
      <ul>
        {(lang === 'ar' ? data.linesAr : data.linesEn).map((l) => <li key={l}>{l}</li>)}
        {data.actual != null && <li dir="auto">{t.cropNumbers(two(data.actual), two(data.expectedLow), two(data.expectedHigh))}</li>}
        <li dir="auto">{t.cropKc(two(data.kc))}</li>
      </ul>
      <p className="hint">{lang === 'ar' ? data.noteAr : data.noteEn}</p>
      <p className="attribution" dir="ltr">{data.source}</p>
    </div>
  );
}
