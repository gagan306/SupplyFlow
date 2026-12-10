import type { ReactNode } from 'react';
import { strings } from '@/content/strings';

type BadgeTone = 'emerald' | 'amber' | 'rose' | 'sky' | 'slate' | 'indigo' | 'teal';

const toneClasses: Record<BadgeTone, string> = {
  emerald: 'bg-emerald-50 text-emerald-700 ring-emerald-600/20',
  amber: 'bg-amber-50 text-amber-800 ring-amber-600/25',
  rose: 'bg-rose-50 text-rose-700 ring-rose-600/20',
  sky: 'bg-sky-50 text-sky-700 ring-sky-600/20',
  slate: 'bg-slate-100 text-slate-700 ring-slate-500/20',
  indigo: 'bg-indigo-50 text-indigo-700 ring-indigo-600/20',
  teal: 'bg-teal-50 text-teal-800 ring-teal-600/20',
};

export function StatusBadge({
  label,
  tone = 'slate',
}: {
  label: string;
  tone?: BadgeTone;
}) {
  return (
    <span
      className={`inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold ring-1 ring-inset ${toneClasses[tone]}`}
    >
      <span className="h-1.5 w-1.5 rounded-full bg-current opacity-80" />
      {label}
    </span>
  );
}

export function statusToneFor(value: string): BadgeTone {
  const v = value.toLowerCase();
  if (
    ['available', 'approved', 'received', 'closed', 'completed', 'new', 'good', 'qr', 'true'].includes(v)
  ) {
    return 'emerald';
  }
  if (
    ['submitted', 'pending', 'partiallyapproved', 'escalated', 'intransit', 'dispatched', 'fair', 'poor', 'high'].includes(v)
  ) {
    return 'amber';
  }
  if (['overdue', 'rejected', 'lost', 'damaged', 'urgent', 'critical', 'retired', 'false'].includes(v)) {
    return 'rose';
  }
  if (['checkedout', 'open', 'confirmed', 'reusable'].includes(v)) {
    return 'indigo';
  }
  if (['consumable', 'maintenance'].includes(v)) {
    return 'sky';
  }
  return 'slate';
}

export function ModuleHeader({
  eyebrow,
  title,
  description,
  actions,
}: {
  eyebrow: string;
  title: string;
  description: string;
  actions?: ReactNode;
}) {
  return (
    <div className="mb-6 flex flex-col gap-4 border-b border-slate-200/80 pb-5 sm:flex-row sm:items-end sm:justify-between">
      <div>
        <p className="text-xs font-semibold uppercase tracking-widest text-teal-700">{eyebrow}</p>
        <h1 className="mt-1 font-display text-2xl font-bold tracking-tight text-slate-900">{title}</h1>
        <p className="mt-1 text-sm text-slate-600">{description}</p>
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2.5">{actions}</div>}
    </div>
  );
}

export function MetricCard({
  label,
  value,
  subtext,
  accent = 'teal',
  icon,
}: {
  label: string;
  value: string | number;
  subtext?: string;
  accent?: 'teal' | 'indigo' | 'amber' | 'rose' | 'slate';
  icon?: ReactNode;
}) {
  const accentStyles = {
    teal: 'border-t-teal-600 bg-white',
    indigo: 'border-t-indigo-600 bg-white',
    amber: 'border-t-amber-500 bg-white',
    rose: 'border-t-rose-600 bg-white',
    slate: 'border-t-slate-700 bg-white',
  }[accent];

  return (
    <div
      className={`rounded-xl border border-slate-200/90 border-t-4 ${accentStyles} p-4 shadow-xs transition hover:shadow-md`}
    >
      <div className="flex items-start justify-between gap-2">
        <span className="text-xs font-semibold uppercase tracking-wider text-slate-500">{label}</span>
        {icon && <span className="text-slate-400">{icon}</span>}
      </div>
      <div className="mt-2 font-display text-2xl font-bold tabular-nums text-slate-900">{value}</div>
      {subtext && <p className="mt-1 text-xs text-slate-500">{subtext}</p>}
    </div>
  );
}

export function Panel({
  title,
  subtitle,
  right,
  children,
}: {
  title: string;
  subtitle?: string;
  right?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className="overflow-hidden rounded-xl border border-slate-200/90 bg-white shadow-xs">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-5 py-3.5">
        <div>
          <h2 className="font-display text-sm font-bold text-slate-900">{title}</h2>
          {subtitle && <p className="text-xs text-slate-500">{subtitle}</p>}
        </div>
        {right}
      </div>
      <div className="p-5">{children}</div>
    </section>
  );
}

export function LoadingState({ label = strings.common.loading }: { label?: string }) {
  return (
    <div className="flex items-center justify-center rounded-xl border border-dashed border-slate-200 bg-white/70 p-10 text-sm text-slate-500">
      <div className="mr-3 h-4 w-4 animate-spin rounded-full border-2 border-teal-600 border-t-transparent" />
      {label}
    </div>
  );
}

export function ErrorBanner({ message }: { message: string }) {
  return (
    <div className="rounded-xl border border-rose-200 bg-rose-50 px-4 py-3 text-sm font-medium text-rose-800">
      {message}
    </div>
  );
}
