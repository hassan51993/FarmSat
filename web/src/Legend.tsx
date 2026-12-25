import type { Report } from './types';

export default function Legend({ legend, low, high, midLabel }: { legend: Report['legend']; low: string; high: string; midLabel?: string }) {
  const min = legend[0].value;
  const max = legend[legend.length - 1].value;
  const gradient = legend.map((s) => `${s.color} ${((s.value - min) / (max - min)) * 100}%`).join(', ');
  const mid = legend[Math.floor(legend.length / 2)].value;
  return (
    <div className="legend" data-testid="legend" dir="ltr">
      <div className="legend-bar" style={{ background: `linear-gradient(to right, ${gradient})` }} />
      <div className="legend-labels">
        <span>{min.toFixed(1)} · {low}</span>
        <span>{midLabel ?? Number(mid.toFixed(2))}</span>
        <span>{max.toFixed(1)} · {high}</span>
      </div>
    </div>
  );
}
