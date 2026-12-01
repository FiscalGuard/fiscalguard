import { AlertTriangle, Bell, RefreshCw, ShieldAlert, ShieldCheck } from 'lucide-react';
import { useEffect, useMemo, useState } from 'react';
import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import type { AlertItem } from '../../types/api';
import { severityClass, severityLabel } from '../../utils/status';

export function AlertsPage() {
  const [alerts, setAlerts] = useState<AlertItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [filter, setFilter] = useState<'all' | 'unread'>('all');
  const [updatingId, setUpdatingId] = useState<string | null>(null);

  const loadAlerts = () => {
    setLoading(true);
    setError('');
    api<AlertItem[]>('/api/alerts')
      .then(setAlerts)
      .catch((err) => setError(err.message))
      .finally(() => setLoading(false));
  };

  useEffect(loadAlerts, []);

  const unreadCount = useMemo(() => alerts.filter(alert => !alert.isRead).length, [alerts]);
  const visibleAlerts = filter === 'unread' ? alerts.filter(alert => !alert.isRead) : alerts;

  const markRead = async (alertId: string) => {
    setUpdatingId(alertId);
    setError('');
    try {
      await api<void>(`/api/alerts/${alertId}/read`, { method: 'PATCH' });
      setAlerts(current => current.map(alert => alert.id === alertId ? { ...alert, isRead: true } : alert));
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível atualizar o alerta.');
    } finally {
      setUpdatingId(null);
    }
  };

  return (
    <div className="space-y-5">
      <header className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-fiscal-blue"><Bell size={15} /> Acompanhamento da carteira</div>
          <h1 className="mt-1 text-2xl font-bold text-fiscal-navy">Central de alertas</h1>
          <p className="mt-1 max-w-2xl text-sm text-slate-500">Avisa quando uma consulta encontra uma pendência nova ou quando uma pendência resolvida reaparece. Abra a empresa para analisar e acompanhar a providência.</p>
        </div>
        <div className="flex items-center gap-2">
          <span className="rounded-md bg-blue-50 px-3 py-2 text-sm font-semibold text-fiscal-blue">{unreadCount} não lidos</span>
          <button className="btn-secondary" onClick={loadAlerts} disabled={loading}><RefreshCw size={15} className={loading ? 'animate-spin' : ''} /> Atualizar</button>
        </div>
      </header>

      <section className="rounded-md border border-slate-200 bg-white p-4 shadow-sm">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="text-sm font-semibold text-fiscal-ink">Como usar esta central</h2>
            <p className="mt-1 text-xs text-slate-500">O aviso registra a detecção; a análise e a resolução são acompanhadas na empresa e em Pendências. Falhas de consulta indicam indisponibilidade da fonte, não irregularidade fiscal. E-mail depende do plano e da configuração do ambiente.</p>
          </div>
          <span className="rounded-full bg-slate-100 px-3 py-1 text-xs font-medium text-slate-600">Marcar como lido confirma ciência, não encerra a pendência</span>
        </div>
        <div className="mt-3 grid gap-3 sm:grid-cols-3">
          <AlertCategory icon={ShieldAlert} title="Nova pendência" description="Primeiro registro de um sinal fiscal para a empresa." />
          <AlertCategory icon={RefreshCw} title="Sinal recorrente" description="Pendência resolvida que volta em uma nova consulta." />
          <AlertCategory icon={AlertTriangle} title="Falha de consulta" description="Erro da fonte externa. Indica que a consulta precisa ser refeita, não que a empresa esteja irregular." />
        </div>
      </section>

      {error && <div className="rounded-md border border-rose-200 bg-rose-50 p-4 text-sm text-rose-700">{error}</div>}

      <div className="flex gap-2" role="tablist" aria-label="Filtro de alertas">
        <FilterButton selected={filter === 'all'} onClick={() => setFilter('all')}>Todos ({alerts.length})</FilterButton>
        <FilterButton selected={filter === 'unread'} onClick={() => setFilter('unread')}>Não lidos ({unreadCount})</FilterButton>
      </div>

      {loading && <div className="rounded-md border border-slate-200 bg-white p-4 text-sm text-slate-600">Carregando alertas…</div>}
      {!loading && visibleAlerts.length === 0 && <div className="rounded-md border border-slate-200 bg-white p-8 text-center">
        <ShieldCheck size={24} className="mx-auto text-emerald-600" />
        <p className="mt-2 font-semibold text-slate-700">{filter === 'unread' ? 'Nenhum alerta não lido.' : 'Nenhum alerta registrado.'}</p>
        <p className="mt-1 text-sm text-slate-500">Novos sinais aparecerão aqui após as rotinas de consulta.</p>
      </div>}

      {!loading && visibleAlerts.map(alert => <article key={alert.id} className={`rounded-md border bg-white p-4 shadow-sm ${alert.isRead ? 'border-slate-200' : 'border-fiscal-blue'}`}>
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <span className={`rounded-full px-2 py-0.5 text-xs font-semibold ${severityClass(alert.severity)}`}>{severityLabel(alert.severity)}</span>
              <span className="text-xs font-medium text-slate-500">{alertTypeLabel(alert.type, alert.issueType)}</span>
              <h2 className="font-semibold text-fiscal-ink">{alert.issueType === 'IntegrationFailure' || alert.issueType === 5 || alert.issueType === '5' ? 'Falha na consulta fiscal' : alert.title}</h2>
            </div>
            <p className="mt-2 text-sm leading-5 text-slate-600">{alert.message}</p>
            <p className="mt-2 text-xs text-slate-400">{new Date(alert.createdAt).toLocaleString('pt-BR')}</p>
            <div className="mt-3 flex flex-wrap gap-2">
              {alert.companyId && <Link className="text-sm font-semibold text-fiscal-blue hover:underline" to={`/app/empresas/${alert.companyId}`}>Abrir empresa</Link>}
              {alert.fiscalIssueId && <Link className="text-sm font-semibold text-fiscal-blue hover:underline" to="/app/pendencias">Ver pendências</Link>}
            </div>
          </div>
          {!alert.isRead && <button className="btn-secondary shrink-0 text-sm" onClick={() => void markRead(alert.id)} disabled={updatingId === alert.id}>
            {updatingId === alert.id ? 'Salvando…' : 'Marcar como lido'}
          </button>}
        </div>
      </article>)}
    </div>
  );
}

function alertTypeLabel(type: string, issueType?: string | number) {
  if (issueType === 'IntegrationFailure' || issueType === 5 || issueType === '5') return 'Falha de consulta';
  const labels: Record<string, string> = {
    NewIssue: 'Nova pendência', '1': 'Nova pendência',
    SeverityIncrease: 'Aumento de gravidade', '2': 'Aumento de gravidade',
    IssueReopened: 'Pendência reaberta', '3': 'Pendência reaberta',
    RepeatedQueryFailure: 'Falha recorrente na consulta', '4': 'Falha recorrente na consulta',
    TrialEnding: 'Avaliação próxima do fim', '5': 'Avaliação próxima do fim',
    PlanLimitNear: 'Limite do plano próximo', '6': 'Limite do plano próximo'
  };
  return labels[type] || 'Alerta fiscal';
}

function FilterButton({ selected, onClick, children }: { selected: boolean; onClick: () => void; children: ReactNode }) {
  return <button type="button" role="tab" aria-selected={selected} onClick={onClick} className={`rounded-md px-3 py-2 text-sm font-semibold ${selected ? 'bg-fiscal-navy text-white' : 'bg-white text-slate-600 hover:bg-slate-100'}`}>{children}</button>;
}

function AlertCategory({ icon: Icon, title, description }: { icon: typeof AlertTriangle; title: string; description: string }) {
  return <div className="rounded-md bg-slate-50 p-3">
    <Icon className="text-fiscal-blue" size={17} />
    <div className="mt-2 text-sm font-semibold text-fiscal-ink">{title}</div>
    <p className="mt-1 text-xs leading-5 text-slate-500">{description}</p>
  </div>;
}
