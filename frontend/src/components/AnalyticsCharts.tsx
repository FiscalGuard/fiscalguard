import {
  ArcElement,
  BarElement,
  CategoryScale,
  Chart as ChartJS,
  Legend,
  LinearScale,
  RadialLinearScale,
  Tooltip
} from 'chart.js';
import type { ChartData, ChartOptions } from 'chart.js';
import { Bar, PolarArea } from 'react-chartjs-2';
import type { DashboardMonthActivity } from '../types/api';

ChartJS.register(ArcElement, BarElement, CategoryScale, LinearScale, RadialLinearScale, Tooltip, Legend);

type ActivityKey = keyof Pick<DashboardMonthActivity, 'consultations' | 'newIssues' | 'resolvedIssues' | 'regulatoryAssociations'>;

export interface ActivitySeries {
  key: ActivityKey;
  label: string;
  color: string;
}

export function MonthlyActivityChart({ months, series, label }: { months: DashboardMonthActivity[]; series: ActivitySeries[]; label: string }) {
  const monthLabel = (year: number, month: number) => new Intl.DateTimeFormat('pt-BR', { month: 'short' }).format(new Date(year, month - 1, 1));
  const chartData: ChartData<'bar', number[], string> = {
    labels: months.map(item => monthLabel(item.year, item.month)),
    datasets: series.map(item => ({
      label: item.label,
      data: months.map(month => month[item.key]),
      backgroundColor: item.color,
      borderRadius: 4,
      maxBarThickness: 28
    }))
  };
  const options: ChartOptions<'bar'> = {
    responsive: true,
    maintainAspectRatio: false,
    interaction: { mode: 'index', intersect: false },
    plugins: {
      legend: { position: 'bottom', labels: { usePointStyle: true, boxWidth: 8, padding: 16, color: '#475569', font: { size: 11 } } },
      tooltip: { enabled: true }
    },
    scales: {
      x: { grid: { display: false }, ticks: { color: '#64748b', maxRotation: 0 } },
      y: { beginAtZero: true, ticks: { precision: 0, color: '#64748b' }, grid: { color: '#e2e8f0' } }
    }
  };

  return months.length === 0
    ? <ChartEmpty message="O histórico mensal aparecerá após as primeiras execuções." />
    : <div className="h-72 w-full" role="img" aria-label={label}><Bar data={chartData} options={options} /></div>;
}

export function PolarDistributionChart({ segments, totalLabel }: { segments: { label: string; value: number; color: string }[]; totalLabel: string }) {
  const total = segments.reduce((sum, segment) => sum + segment.value, 0);
  const data: ChartData<'polarArea', number[], string> = {
    labels: segments.map(segment => segment.label),
    datasets: [{
      data: segments.map(segment => segment.value),
      backgroundColor: segments.map(segment => `${segment.color}cc`),
      borderColor: '#ffffff',
      borderWidth: 2
    }]
  };
  const options: ChartOptions<'polarArea'> = {
    responsive: true,
    maintainAspectRatio: false,
    scales: { r: { beginAtZero: true, ticks: { precision: 0, display: false }, grid: { color: '#e2e8f0' } } },
    plugins: {
      legend: { display: false },
      tooltip: { callbacks: { label: context => `${context.label}: ${context.parsed.r}` } }
    }
  };

  return <div>
    {total > 0 ? <div className="mx-auto h-56 max-w-sm" role="img" aria-label={`${totalLabel}: ${total}`}><PolarArea data={data} options={options} /></div> : <ChartEmpty message="Ainda não há dados para exibir." />}
    <div className="mt-3 grid grid-cols-1 gap-2 sm:grid-cols-2">
      {segments.map(segment => <div key={segment.label} className="flex items-center justify-between gap-2 text-sm">
        <span className="inline-flex min-w-0 items-center gap-2 text-slate-600"><span className="h-2.5 w-2.5 shrink-0 rounded-full" style={{ backgroundColor: segment.color }} />{segment.label}</span>
        <strong className="text-fiscal-navy">{segment.value}</strong>
      </div>)}
    </div>
  </div>;
}

function ChartEmpty({ message }: { message: string }) {
  return <div className="flex h-56 items-center justify-center rounded-md bg-slate-50 px-4 text-center text-sm text-slate-500">{message}</div>;
}
