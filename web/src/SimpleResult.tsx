import type { Dict, Lang } from './i18n';
import { pct } from './format';
import type { Plain } from './types';

export type SinceLast = { kind: 'same' | 'better' | 'worse' | 'equal'; date: string; before: number; now: number } | null;

const LIGHT_COLOR: Record<string, string> = { green: '#1a9850', yellow: '#e0a800', red: '#c62828', grey: '#8a948b' };

/** The result for a land owner who is not an expert: a traffic light, what to do this week, and no index names. */
export default function SimpleResult({ plain, imageDate, since, t, lang }: { plain: Plain; imageDate: string; since: SinceLast; t: Dict; lang: Lang }) {
  const ar = lang === 'ar';
  const todo = ar ? plain.doAr : plain.doEn;
  return (
    <div className={`verdict ${plain.light}`} data-testid="verdict" data-light={plain.light}>
      <div className="verdict-head">
        <span className="light" style={{ background: LIGHT_COLOR[plain.light] }} aria-hidden />
        <h2 data-testid="verdict-title">{ar ? plain.titleAr : plain.titleEn}</h2>
      </div>
      <p className="hint">{t.imageFrom(imageDate)}</p>
      {since && (
        <p className={`since ${since.kind}`} data-testid="since">
          {since.kind === 'same' ? t.sinceSame : (
            <>
              <b>{since.kind === 'better' ? t.sinceBetter : since.kind === 'worse' ? t.sinceWorse : t.sinceEqual}.</b>{' '}
              {t.sinceDetail(since.date, pct(since.before), pct(since.now))}
            </>
          )}
        </p>
      )}
      <h3>{t.whatToDo}</h3>
      <ul data-testid="todo">{todo.map((d) => <li key={d}>{d}</li>)}</ul>
      <div className="simple-legend">
        {t.simpleLegend.map((l, i) => (
          <span key={l}><i style={{ background: ['#1a9850', '#e0c04a', '#b35806'][i] }} />{l}</span>
        ))}
      </div>
      <p className="hint">{t.tapHint}</p>
      <p className="note">{ar ? plain.noteAr : plain.noteEn}</p>
    </div>
  );
}
