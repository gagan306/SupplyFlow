import type { ReactNode } from 'react';

export type ChartTone = 'teal' | 'emerald' | 'amber' | 'rose' | 'indigo' | 'sky' | 'slate';

const toneHex: Record<ChartTone, string> = {
  teal: '#0d9488',
  emerald: '#059669',
  amber: '#d97706',
  rose: '#e11d48',
  indigo: '#4f46e5',
  sky: '#0284c7',
  slate: '#64748b',
};

export interface ChartSegment {
  label: string;
  value: number;
  tone?: ChartTone;
}

const RADIUS = 15.9155; // circumference is ~100, so values map directly to percentages
const CIRCUMFERENCE = 2 * Math.PI * RADIUS;

export function DonutChart({
  segments,
  centerValue,
  centerLabel,
  caption,
}: {
  segments: ChartSegment[];
  centerValue?: ReactNode;
  centerLabel?: string;
  caption?: string;
}) {
  const visible = segments.filter((segment) => segment.value > 0);
  const total = visible.reduce((sum, segment) => sum + segment.value, 0);

  let offset = 0;
  const arcs = visible.map((segment) => {
    const length = total > 0 ? (segment.value / total) * CIRCUMFERENCE : 0;
    const arc = (
      <circle
        key={segment.label}
        cx="21"
        cy="21"
        r={RADIUS}
        fill="none"
        stroke={toneHex[segment.tone ?? 'teal']}
        strokeWidth="5"
        strokeDasharray={`${length} ${CIRCUMFERENCE - length}`}
        strokeDashoffset={-offset}
      />
    );
    offset += length;
    return arc;
  });

  return (
    <div>
      <div className="flex flex-wrap items-center gap-5">
        <div className="relative h-36 w-36 shrink-0">
          <svg
            viewBox="0 0 42 42"
            className="h-full w-full -rotate-90"
            role="img"
            aria-label={visible.map((segment) => `${segment.label}: ${segment.value}`).join(', ')}
          >
            <circle cx="21" cy="21" r={RADIUS} fill="none" stroke="#e2e8f0" strokeWidth="5" />
            {arcs}
          </svg>
          <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
            {centerValue !== undefined && (
              <span className="font-display text-2xl font-bold tabular-nums text-slate-900">{centerValue}</span>
            )}
            {centerLabel && (
              <span className="mt-0.5 max-w-24 text-xs font-semibold uppercase tracking-wide text-slate-500">
                {centerLabel}
              </span>
            )}
          </div>
        </div>

        <ul className="min-w-0 flex-1 space-y-2">
          {visible.length === 0 && <li className="text-sm text-slate-500">Nothing recorded yet.</li>}
          {visible.map((segment) => (
            <li key={segment.label} className="flex items-center justify-between gap-3 text-sm">
              <span className="flex min-w-0 items-center gap-2 text-slate-700">
                <span
                  className="h-2.5 w-2.5 shrink-0 rounded-full"
                  style={{ backgroundColor: toneHex[segment.tone ?? 'teal'] }}
                />
                <span className="truncate">{segment.label}</span>
              </span>
              <span className="font-semibold tabular-nums text-slate-900">{segment.value}</span>
            </li>
          ))}
        </ul>
      </div>
      {caption && <p className="mt-3 text-sm text-slate-500">{caption}</p>}
    </div>
  );
}

export interface BarListItem {
  label: string;
  value: number;
  hint?: string;
  tone?: ChartTone;
}

export function BarList({ items }: { items: BarListItem[] }) {
  const max = Math.max(...items.map((item) => item.value), 1);

  return (
    <ul className="space-y-3.5">
      {items.map((item) => (
        <li key={item.label}>
          <div className="flex items-baseline justify-between gap-3 text-sm">
            <span className="font-medium text-slate-700">{item.label}</span>
            <span className="shrink-0 font-semibold tabular-nums text-slate-900">
              {item.value}
              {item.hint && <span className="ml-2 font-normal text-slate-500">{item.hint}</span>}
            </span>
          </div>
          <div className="mt-1.5 h-2.5 overflow-hidden rounded-full bg-slate-100">
            <div
              className="h-full rounded-full transition-all"
              style={{
                width: `${Math.max(item.value > 0 ? 4 : 0, (item.value / max) * 100)}%`,
                backgroundColor: toneHex[item.tone ?? 'teal'],
              }}
            />
          </div>
        </li>
      ))}
    </ul>
  );
}
