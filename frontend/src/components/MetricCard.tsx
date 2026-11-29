import type { LucideIcon } from 'lucide-react';

type MetricCardProps = {
  icon: LucideIcon;
  label: string;
  value: number | string;
  tone?: 'blue' | 'emerald' | 'rose' | 'amber' | 'purple' | 'teal';
  description?: string;
};

const tones = {
  blue: 'bg-blue-50 text-fiscal-blue',
  emerald: 'bg-emerald-50 text-emerald-600',
  rose: 'bg-rose-50 text-rose-600',
  amber: 'bg-amber-50 text-amber-600',
  purple: 'bg-violet-50 text-violet-600',
  teal: 'bg-teal-50 text-teal-600'
};

export function MetricCard({
  icon: Icon,
  label,
  value,
  tone = 'blue',
  description
}: MetricCardProps) {
  return (
    <div
      className="
        group flex h-full min-w-0 flex-col
        rounded-xl border border-slate-200
        bg-white p-5 shadow-sm
        motion-safe:transition-all duration-200
        motion-safe:hover:-translate-y-0.5
        hover:border-slate-300 hover:shadow-md
      "
    >
      <div className="flex items-center justify-between gap-3">
        <div className="text-sm font-medium leading-5 text-slate-500">
          {label}
        </div>

        <div
          className={`
            flex h-10 w-10 shrink-0 items-center
            justify-center rounded-lg
            ${tones[tone]}
          `}
        >
          <Icon
            size={21}
            strokeWidth={1.8}
            aria-hidden="true"
          />
        </div>
      </div>

      <div className="mt-3 text-3xl font-bold tracking-tight tabular-nums text-fiscal-navy">
        {value}
      </div>

      {description && (
        <div className="mt-auto pt-4">
          <p className="border-t border-slate-100 pt-3 text-xs leading-5 text-slate-500">
            {description}
          </p>
        </div>
      )}
    </div>
  );
}