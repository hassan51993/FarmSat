import Legend from './Legend';
import { num, pct } from './format';
import type { CompareResponse } from './types';

type Labels = {
  before: string; after: string; change: string; ndvi: string; loss: string; gain: string; same: string;
  mean: (before: string, after: string, delta: string) => string;
  shares: (up: string, down: string) => string;
};

/** Before, after and change side by side, each image cropped to the field on the same grid. */
export default function CompareView({ data, lang, labels }: { data: CompareResponse; lang: 'ar' | 'en'; labels: Labels }) {
  const b = data.before.report;
  const a = data.after.report;
  const delta = data.change.meanChange;
  const cards = [
    { key: 'before', title: labels.before, date: b.scene.datetime.slice(0, 10), src: data.before.images.ndvi, alt: `${labels.ndvi} ${b.scene.datetime.slice(0, 10)}` },
    { key: 'after', title: labels.after, date: a.scene.datetime.slice(0, 10), src: data.after.images.ndvi, alt: `${labels.ndvi} ${a.scene.datetime.slice(0, 10)}` },
    { key: 'change', title: labels.change, date: '', src: data.changeImage, alt: labels.change },
  ];
  return (
    <div className="compare" data-testid="compare-result">
      <h3 data-testid="compare-headline">{lang === 'ar' ? data.headlineAr : data.headlineEn}</h3>
      <div className="compare-grid">
        {cards.map((c) => (
          <figure key={c.key} data-testid={`compare-${c.key}`}>
            <img src={c.src} alt={c.alt} />
            <figcaption>
              <b>{c.title}</b>
              {c.date && <><br /><span dir="ltr">{c.date}</span></>}
            </figcaption>
          </figure>
        ))}
      </div>
      <Legend legend={data.changeLegend} low={labels.loss} high={labels.gain} midLabel={labels.same} />
      <p className="hint">
        <span dir="ltr">{labels.mean(num(b.ndvi.mean), num(a.ndvi.mean), `${delta >= 0 ? '+' : ''}${num(delta)}`)}</span>
      </p>
      <p className="hint">{labels.shares(pct(data.change.improvedShare), pct(data.change.declinedShare))}</p>
      {data.warnings.map((w) => <p className="warn" key={w} dir="ltr">{w}</p>)}
    </div>
  );
}
