import { useEffect, useState } from 'react';
import { api } from '../../services/api';
import type { FiscalIssue, FiscalIssueDetails, IssueStatus, OrganizationUser } from '../../types/api';
import { severityClass, severityLabel } from '../../utils/status';

const statusOptions: { value: IssueStatus | ''; label: string }[] = [
  { value: '', label: 'Todos os status' },
  { value: 'Open', label: 'Aberto' },
  { value: 'InReview', label: 'Em análise' },
  { value: 'Reopened', label: 'Reaberto' },
  { value: 'Resolved', label: 'Concluído' },
  { value: 'Ignored', label: 'Desconsiderado' }
];

export function IssuesPage() {
  const [issues, setIssues] = useState<FiscalIssue[]>([]);
  const [team, setTeam] = useState<OrganizationUser[]>([]);
  const [details, setDetails] = useState<Record<string, FiscalIssueDetails>>({});
  const [expanded, setExpanded] = useState<string | null>(null);
  const [filter, setFilter] = useState<IssueStatus | ''>('');
  const [busyId, setBusyId] = useState<string | null>(null);
  const [error, setError] = useState('');

  async function load() {
    try {
      setIssues(await api<FiscalIssue[]>('/api/issues'));
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível carregar os casos.');
    }
  }

  useEffect(() => {
    void load();
    api<OrganizationUser[]>('/api/users').then(setTeam).catch(() => setTeam([]));
  }, []);

  async function openCase(issueId: string) {
    const next = expanded === issueId ? null : issueId;
    setExpanded(next);
    setError('');
    if (next && !details[next]) {
      try {
        const loaded = await api<FiscalIssueDetails>(`/api/issues/${next}`);
        setDetails(current => ({ ...current, [next]: loaded }));
      } catch (err) {
        setError(err instanceof Error ? err.message : 'Não foi possível carregar o histórico do caso.');
      }
    }
  }

  async function saveCase(issue: FiscalIssue, form: HTMLFormElement) {
    const values = new FormData(form);
    setBusyId(issue.id);
    setError('');
    try {
      const deadline = String(values.get('dueAt') || '');
      const result = await api<FiscalIssueDetails>(`/api/issues/${issue.id}/case`, {
        method: 'PATCH',
        body: JSON.stringify({
          status: values.get('status'),
          assignedToUserId: values.get('assignedToUserId') || null,
          dueAt: deadline ? new Date(`${deadline}T23:59:00`).toISOString() : null,
          decision: values.get('decision') || null,
          notes: values.get('notes') || null
        })
      });
      setDetails(current => ({ ...current, [issue.id]: result }));
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível salvar o caso.');
    } finally {
      setBusyId(null);
    }
  }

  const visibleIssues = filter ? issues.filter(issue => issue.status === filter) : issues;
  const activeCount = issues.filter(issue => ['Open', 'InReview', 'Reopened'].includes(issue.status)).length;
  const overdueCount = issues.filter(issue => issue.dueAt && new Date(issue.dueAt) < new Date() && ['Open', 'InReview', 'Reopened'].includes(issue.status)).length;

  return (
    <div className="space-y-5">
      <header className="flex flex-wrap items-end justify-between gap-3">
        <div><div className="text-xs font-semibold uppercase tracking-wide text-fiscal-blue">Gestão de ocorrências</div><h1 className="mt-1 text-3xl font-bold text-fiscal-navy">Casos e pendências</h1><p className="mt-1 text-sm text-slate-500">Distribua o trabalho, acompanhe prazos e registre decisões com histórico auditável.</p></div>
        <select value={filter} onChange={event => setFilter(event.target.value as IssueStatus | '')} className="field-input w-auto min-w-48">{statusOptions.map(option => <option key={option.value} value={option.value}>{option.label}</option>)}</select>
      </header>
      <div className="grid gap-3 sm:grid-cols-3"><Summary label="Casos ativos" value={activeCount} /><Summary label="Aguardando prazo" value={issues.filter(issue => !issue.dueAt && ['Open', 'InReview', 'Reopened'].includes(issue.status)).length} /><Summary label="Prazo vencido" value={overdueCount} danger={overdueCount > 0} /></div>
      {error && <div className="rounded-md bg-rose-50 p-3 text-sm text-rose-700">{error}</div>}
      {visibleIssues.length === 0 ? <div className="rounded-md border border-dashed border-slate-300 bg-white p-10 text-center"><h2 className="font-semibold text-fiscal-navy">Nenhum caso encontrado</h2><p className="mt-1 text-sm text-slate-500">Os sinais identificados nas consultas aparecerão aqui para acompanhamento.</p></div> :
        <div className="space-y-3">{visibleIssues.map(issue => {
          const detail = details[issue.id];
          const overdue = issue.dueAt && new Date(issue.dueAt) < new Date() && ['Open', 'InReview', 'Reopened'].includes(issue.status);
          return <article key={issue.id} className="overflow-hidden rounded-md border border-slate-200 bg-white shadow-sm">
            <button type="button" onClick={() => void openCase(issue.id)} className="flex w-full flex-wrap items-start justify-between gap-3 p-4 text-left hover:bg-slate-50">
              <span className="min-w-0"><span className="block font-semibold text-fiscal-ink">{issue.title}</span><span className="mt-1 block text-sm text-slate-500">{issue.companyName} · detectado em {new Date(issue.detectedAt).toLocaleDateString('pt-BR')}</span><span className="mt-2 block text-sm leading-6 text-slate-600">{issue.description}</span></span>
              <span className="flex shrink-0 flex-wrap items-center gap-2"><span className={`rounded-md px-2 py-1 text-xs font-semibold ${severityClass(issue.severity)}`}>{severityLabel(issue.severity)}</span><span className={`rounded-md px-2 py-1 text-xs font-semibold ${overdue ? 'bg-rose-50 text-rose-700' : 'bg-slate-100 text-slate-700'}`}>{overdue ? 'Prazo vencido' : statusLabel(issue.status)}</span></span>
            </button>
            <div className="grid gap-2 border-t border-slate-100 bg-slate-50 px-4 py-3 text-xs text-slate-600 sm:grid-cols-3"><span>Responsável: <strong>{issue.assignedToName || 'Não atribuído'}</strong></span><span>Prazo: <strong>{issue.dueAt ? new Date(issue.dueAt).toLocaleDateString('pt-BR') : 'Não definido'}</strong></span><span>Decisão: <strong>{issue.decision || 'Pendente de análise'}</strong></span></div>
            {expanded === issue.id && <div className="space-y-4 border-t border-slate-200 p-4">
              <div className="rounded-md bg-blue-50 p-3 text-sm text-slate-700"><strong className="text-fiscal-navy">Ação recomendada:</strong> {issue.recommendation || 'Validar a evidência nos canais oficiais, registrar a análise e orientar o cliente.'}<span className="mt-1 block text-xs text-slate-500">Evidência: {issue.evidenceType}</span></div>
              <form onSubmit={event => { event.preventDefault(); void saveCase(issue, event.currentTarget); }} className="grid gap-3 md:grid-cols-2">
                <label className="field-label">Status<select name="status" defaultValue={issue.status} className="field-input mt-1">{statusOptions.filter(option => option.value).map(option => <option key={option.value} value={option.value}>{option.label}</option>)}</select></label>
                <label className="field-label">Responsável<select name="assignedToUserId" defaultValue={issue.assignedToUserId || ''} className="field-input mt-1"><option value="">Sem responsável</option>{team.filter(member => member.isActive).map(member => <option key={member.userId} value={member.userId}>{member.name}</option>)}</select></label>
                <label className="field-label">Prazo<input name="dueAt" type="date" defaultValue={dateInputValue(issue.dueAt)} className="field-input mt-1" /></label>
                <label className="field-label md:col-span-2">Decisão profissional<textarea name="decision" defaultValue={issue.decision || ''} maxLength={2000} rows={2} placeholder="Registre validações, conclusão e fundamento para o encerramento." className="field-input mt-1" /></label>
                <label className="field-label md:col-span-2">Anotação de acompanhamento<textarea name="notes" defaultValue={issue.notes || ''} maxLength={4000} rows={2} placeholder="Registre contato com o cliente, documentos recebidos e próximos passos." className="field-input mt-1" /></label>
                <div className="flex flex-wrap items-center justify-between gap-2 md:col-span-2"><button className="btn-primary" disabled={busyId === issue.id}>{busyId === issue.id ? 'Salvando...' : 'Salvar acompanhamento'}</button><span className="text-xs text-slate-500">Para concluir ou desconsiderar, é necessário registrar uma decisão.</span></div>
              </form>
              <section className="border-t border-slate-100 pt-3"><h3 className="text-sm font-semibold text-fiscal-navy">Trilha de auditoria</h3>{detail?.history.length ? <ol className="mt-3 space-y-3">{detail.history.map(entry => <li key={entry.id} className="border-l-2 border-blue-200 pl-3"><p className="text-xs font-semibold text-slate-700">{actionLabel(entry.action)} · {new Date(entry.createdAt).toLocaleString('pt-BR')}</p><p className="mt-1 text-xs text-slate-600">{changeSummary(entry)}</p><p className="mt-1 text-xs text-slate-500">{entry.actorName || 'Rotina automática'}{entry.notes ? ` — ${entry.notes}` : ''}</p></li>)}</ol> : <p className="mt-2 text-xs text-slate-500">{detail ? 'Ainda não há alterações registradas.' : 'Carregando histórico…'}</p>}</section>
            </div>}
          </article>;
        })}</div>}
    </div>
  );
}

function Summary({ label, value, danger = false }: { label: string; value: number; danger?: boolean }) {
  return <div className="rounded-md border border-slate-200 bg-white p-4 shadow-sm"><div className="text-xs font-semibold uppercase tracking-wide text-slate-500">{label}</div><div className={`mt-2 text-2xl font-bold ${danger ? 'text-rose-700' : 'text-fiscal-navy'}`}>{value}</div></div>;
}

function statusLabel(status: IssueStatus) { return ({ Open: 'Aberto', InReview: 'Em análise', Reopened: 'Reaberto', Resolved: 'Concluído', Ignored: 'Desconsiderado' } as Record<IssueStatus, string>)[status]; }
function actionLabel(action: string) { return ({ status_changed: 'Status atualizado', assignee_changed: 'Responsável atualizado', deadline_changed: 'Prazo atualizado', decision_recorded: 'Decisão registrada', note_added: 'Anotação adicionada', system_resolved: 'Sinal resolvido pela consulta', system_reopened: 'Sinal reaberto pela consulta' } as Record<string, string>)[action] || action; }
function changeSummary(entry: FiscalIssueDetails['history'][number]) {
  const changes = [];
  if (entry.previousStatus !== entry.newStatus) changes.push(`${statusLabel(entry.previousStatus)} → ${statusLabel(entry.newStatus)}`);
  if (entry.previousAssigneeUserId !== entry.newAssigneeUserId) changes.push(`Responsável: ${entry.previousAssigneeName || 'não atribuído'} → ${entry.newAssigneeName || 'não atribuído'}`);
  if (entry.previousDueAt !== entry.newDueAt) changes.push(`Prazo: ${entry.previousDueAt ? new Date(entry.previousDueAt).toLocaleDateString('pt-BR') : 'não definido'} → ${entry.newDueAt ? new Date(entry.newDueAt).toLocaleDateString('pt-BR') : 'não definido'}`);
  if (entry.previousDecision !== entry.newDecision && entry.newDecision) changes.push(`Decisão: ${entry.newDecision}`);
  return changes.join(' · ') || 'Anotação atualizada.';
}
function dateInputValue(value?: string) { if (!value) return ''; const date = new Date(value); return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`; }
