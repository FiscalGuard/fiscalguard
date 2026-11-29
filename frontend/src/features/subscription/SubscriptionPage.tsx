import { useEffect, useState } from 'react';
import {
  Building2,
  Users,
  Check,
  X,
  ShieldCheck,
  CreditCard,
  Clock3,
  Layers,
  ChevronRight,
  AlertCircle,
  Mail,
  History,
  Activity
} from 'lucide-react';

import type { LucideIcon } from 'lucide-react';
import { api } from '../../services/api';
import type { Plan, Subscription } from '../../types/api';

export function SubscriptionPage() {
  const [plans, setPlans] = useState<Plan[]>([]);
  const [subscription, setSubscription] =
    useState<Subscription | null>(null);
  const [error, setError] = useState('');

  async function load() {
    try {
      const [planData, subscriptionData] = await Promise.all([
        api<Plan[]>('/api/plans'),
        api<Subscription>('/api/subscription')
      ]);

      setPlans(planData);
      setSubscription(subscriptionData);
      setError('');
    } catch (err) {
      setError(
        err instanceof Error
          ? err.message
          : 'Erro ao carregar assinatura'
      );
    }
  }

  useEffect(() => {
    load();
  }, []);

  async function changePlan(planCode: string) {
    try {
      await api('/api/subscription/plan', {
        method: 'PATCH',
        body: JSON.stringify({ planCode })
      });

      await load();
    } catch (err) {
      setError(
        err instanceof Error
          ? err.message
          : 'Erro ao alterar plano'
      );
    }
  }

  return (
    <div className="space-y-7 pb-10">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="mb-2 flex items-center gap-2 text-xs font-medium text-slate-500">
            <span>Painel</span>
            <ChevronRight size={13} />
            <span className="text-fiscal-blue">
              Plano e assinatura
            </span>
          </div>

          <h1 className="text-3xl font-bold tracking-tight text-fiscal-navy">
            Plano e assinatura
          </h1>

          <p className="mt-2 text-sm text-slate-500">
            Gerencie sua assinatura e acompanhe os recursos
            disponíveis para o seu escritório.
          </p>
        </div>

        <div className="flex items-center gap-2 rounded-full border border-sky-100 bg-fiscal-mist px-4 py-2 text-xs font-semibold text-fiscal-navy">
          <ShieldCheck size={16} className="text-fiscal-blue" />
          Ambiente FiscalGuard
        </div>
      </div>

      {error && (
        <div
          role="alert"
          className="flex items-center gap-3 rounded-xl border border-rose-200 bg-rose-50 p-4 text-sm text-rose-700"
        >
          <AlertCircle size={19} className="shrink-0" />
          {error}
        </div>
      )}

      {subscription && (
        <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm sm:p-6">
          <div className="flex flex-wrap items-center justify-between gap-4">
            <div className="flex items-center gap-4">
              <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl bg-fiscal-mist text-fiscal-blue">
                <CreditCard size={24} strokeWidth={1.8} />
              </div>

              <div>
                <p className="text-sm font-medium text-slate-500">
                  Assinatura atual
                </p>

                <h2 className="mt-1 text-2xl font-bold tracking-tight text-fiscal-navy">
                  {subscription.planName}
                </h2>
              </div>
            </div>

            <div className="inline-flex items-center gap-2 rounded-full border border-sky-100 bg-fiscal-mist px-3 py-2 text-xs font-semibold text-fiscal-blue">
              <ShieldCheck size={15} />
              {subscription.status}
            </div>
          </div>

          <div className="mt-5 grid gap-5 border-t border-slate-100 pt-5 md:grid-cols-2 md:divide-x md:divide-slate-100">
            <UsageProgress
              icon={Building2}
              label="CNPJs monitorados"
              current={subscription.activeCompanies}
              limit={subscription.cnpjLimit}
            />

            <UsageProgress
              icon={Users}
              label="Usuários ativos"
              current={subscription.activeUsers}
              limit={subscription.userLimit}
            />
          </div>

          {subscription.daysRemaining > 0 && (
            <div className="mt-5 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-100 bg-slate-50 px-4 py-3">
              <div className="flex items-center gap-2 text-sm text-slate-600">
                <Clock3 size={18} className="text-fiscal-blue" />
                Período de avaliação
              </div>

              <span className="text-sm font-semibold text-fiscal-navy">
                {subscription.daysRemaining} dias restantes
              </span>
            </div>
          )}
        </section>
      )}

      <div className="flex items-center gap-3 pt-2">
        <div className="flex h-11 w-11 shrink-0 items-center justify-center rounded-xl bg-fiscal-mist text-fiscal-blue">
          <Layers size={23} />
        </div>

        <div>
          <h2 className="text-lg font-bold text-fiscal-navy">
            Planos disponíveis
          </h2>

          <p className="mt-1 text-sm text-slate-500">
            Escolha o plano que melhor atende às necessidades
            do seu escritório.
          </p>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-5 sm:grid-cols-2 xl:grid-cols-4">
        {plans.map((plan) => (
          <PlanCard
            key={plan.code}
            plan={plan}
            isCurrent={subscription?.planCode === plan.code}
            onSelect={() => changePlan(plan.code)}
          />
        ))}
      </div>

      <div className="flex items-start gap-3 rounded-xl border border-sky-100 bg-fiscal-mist p-5">
        <ShieldCheck
          size={21}
          className="mt-0.5 shrink-0 text-fiscal-blue"
        />

        <div>
          <h3 className="text-sm font-semibold text-fiscal-navy">
            Gerenciamento da assinatura
          </h3>

          <p className="mt-1 text-xs leading-5 text-slate-600">
            Consulte os limites e recursos disponíveis em cada
            plano antes de alterar sua assinatura.
          </p>
        </div>
      </div>
    </div>
  );
}

function UsageProgress({
  icon: Icon,
  label,
  current,
  limit
}: {
  icon: LucideIcon;
  label: string;
  current: number;
  limit: number;
}) {
  const percentage =
    limit > 0
      ? Math.min(100, Math.max(0, (current / limit) * 100))
      : 0;

  const available = Math.max(0, limit - current);

  return (
    <div className="group min-w-0 rounded-xl px-2 py-2 sm:px-4">
      <div className="flex items-center gap-2">
        <Icon
          size={19}
          strokeWidth={1.8}
          className="shrink-0 text-fiscal-blue"
        />

        <span className="text-sm font-medium text-slate-600">
          {label}
        </span>
      </div>

      <div className="mt-3 flex items-end justify-between gap-3">
        <div className="flex items-baseline gap-1.5">
          <span className="text-3xl font-bold tracking-tight text-fiscal-navy">
            {current}
          </span>

          <span className="text-sm font-medium text-slate-400">
            / {limit}
          </span>
        </div>

        <span className="text-sm font-semibold text-fiscal-blue">
          {Math.round(percentage)}%
        </span>
      </div>

      <div
        role="progressbar"
        aria-label={label}
        aria-valuenow={percentage}
        aria-valuemin={0}
        aria-valuemax={100}
        className="mt-3 h-2 overflow-hidden rounded-full bg-slate-100"
      >
        <div
          className="h-full rounded-full bg-fiscal-blue motion-safe:transition-all duration-700 group-hover:bg-sky-500"
          style={{ width: `${percentage}%` }}
        />
      </div>

      <div className="mt-2 flex flex-wrap items-center justify-between gap-2">
        <span className="text-xs text-slate-500">
          {available} disponíveis
        </span>

        <span className="text-xs text-slate-400">
          Limite de {limit}
        </span>
      </div>
    </div>
  );
}

function PlanCard({
  plan,
  isCurrent,
  onSelect
}: {
  plan: Plan;
  isCurrent: boolean;
  onSelect: () => void;
}) {
  return (
    <div
      className={`
        group relative flex h-full flex-col overflow-hidden
        rounded-2xl border bg-white p-5
        motion-safe:transition-all duration-300
        motion-safe:hover:-translate-y-1 hover:shadow-lg
        ${
          isCurrent
            ? 'border-fiscal-blue ring-1 ring-fiscal-blue shadow-md'
            : 'border-slate-200 shadow-sm hover:border-sky-300'
        }
      `}
    >
      <div
        aria-hidden="true"
        className={`
          absolute left-0 top-0 h-1 bg-fiscal-blue
          motion-safe:transition-all duration-300
          ${isCurrent ? 'w-full' : 'w-0 group-hover:w-full'}
        `}
      />

      <div
        aria-hidden="true"
        className="pointer-events-none absolute -right-12 -top-12 h-40 w-40 rounded-full bg-sky-500/5 motion-safe:transition-transform duration-500 motion-safe:group-hover:scale-150"
      />

      <div className="relative flex h-full flex-col">
        <div className="flex items-start justify-between gap-2">
          <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-xl bg-fiscal-mist text-fiscal-blue motion-safe:transition-transform duration-300 motion-safe:group-hover:scale-110">
            <Layers size={24} strokeWidth={1.8} />
          </div>

          {isCurrent && (
            <span className="inline-flex items-center gap-1 rounded-full bg-sky-50 px-2.5 py-1.5 text-[10px] font-bold uppercase tracking-wide text-fiscal-blue">
              <Check size={12} />
              Plano atual
            </span>
          )}
        </div>

        <h3 className="mt-5 text-lg font-bold text-fiscal-navy">
          {plan.name}
        </h3>

        <div className="mt-5 flex flex-wrap items-baseline gap-2">
          <span className="text-4xl font-bold tracking-tight text-fiscal-navy">
            {plan.cnpjLimit}
          </span>

          <span className="text-sm font-medium text-slate-500">
            CNPJs
          </span>
        </div>

        <p className="mt-1 text-xs text-slate-500">
          Limite de empresas monitoradas
        </p>

        <div className="mt-4 flex items-center gap-2 rounded-lg bg-slate-50 px-3 py-3 text-sm text-slate-600">
          <Users size={17} className="text-fiscal-blue" />
          Até {plan.userLimit} usuários
        </div>

        <div className="mt-5 flex-1 space-y-4 border-t border-slate-100 pt-5">
          <p className="text-xs font-semibold uppercase tracking-wide text-slate-400">
            Recursos inclusos
          </p>

          <PlanFeature
            icon={Activity}
            label="Monitoramento automático"
            available={plan.automatedMonitoring}
          />

          <PlanFeature
            icon={Mail}
            label="Alertas por e-mail"
            available={plan.emailAlerts}
          />

          <PlanFeature
            icon={History}
            label="Histórico completo"
            available={plan.fullHistory}
          />
        </div>

        <button
          type="button"
          onClick={onSelect}
          disabled={isCurrent}
          className={`
            mt-6 flex w-full items-center justify-center
            gap-2 rounded-xl border px-4 py-3
            text-sm font-semibold transition-colors
            ${
              isCurrent
                ? 'cursor-not-allowed border-sky-100 bg-fiscal-mist text-fiscal-blue'
                : 'border-fiscal-navy bg-fiscal-navy text-white hover:border-fiscal-blue hover:bg-fiscal-blue'
            }
          `}
        >
          {isCurrent ? (
            <>
              <Check size={17} />
              Plano atual
            </>
          ) : (
            <>
              Selecionar plano
              <ChevronRight size={17} />
            </>
          )}
        </button>
      </div>
    </div>
  );
}

function PlanFeature({
  icon: Icon,
  label,
  available
}: {
  icon: LucideIcon;
  label: string;
  available: boolean;
}) {
  return (
    <div className="flex items-center gap-2">
      <div
        className={`
          flex h-6 w-6 shrink-0 items-center justify-center
          rounded-full
          ${
            available
              ? 'bg-emerald-50 text-emerald-600'
              : 'bg-slate-100 text-slate-400'
          }
        `}
      >
        {available ? (
          <Check size={14} strokeWidth={2.5} />
        ) : (
          <X size={14} />
        )}
      </div>

      <Icon
        size={15}
        className={`shrink-0 ${
          available ? 'text-slate-500' : 'text-slate-400'
        }`}
      />

      <span
        className={`text-xs leading-5 ${
          available ? 'text-slate-700' : 'text-slate-500'
        }`}
      >
        {label}

        <span className="sr-only">
          {available ? ' — Disponível' : ' — Indisponível'}
        </span>
      </span>
    </div>
  );
}