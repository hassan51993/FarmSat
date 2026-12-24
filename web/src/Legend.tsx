import type { Report } from './types';

export default function Legend({ legend }: { legend: Report['legend'] }) {
  const max = legend[legend.length - 1].value;
  const gradient = legend.map((s) => `${s.color} ${(s.value / max) * 100}%`).join(', ');
  return (
    <div className="legend" data-testid="legend" dir="ltr">
      <div className="legend-bar" style={{ background: `linear-gradient(to right, ${gradient})` }} />
      <div className="legend-labels">
        <span>0 · رمل</span>
        <span>0.3</span>
        <span>{max.toFixed(1)} · زرع كثيف</span>
      </div>
    </div>
  );
}
