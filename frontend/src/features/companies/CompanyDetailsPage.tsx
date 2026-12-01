import { AlertTriangle, ArrowLeft, BriefcaseBusiness, Building2, CheckCircle2, ClipboardCheck, Clock, Download, FileCheck2, Lightbulb, Pencil, RefreshCw, ShieldCheck, Siren, Trash2 } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api, downloadApiFile } from '../../services/api';
import type { CompanyAudit, CompanyDetails, FeatureFlags, FiscalConsultation, FiscalIssue, OrganizationUser } from '../../types/api';
import { fiscalStatusMeta, riskClass, severityClass } from '../../utils/status';

export function CompanyDetailsPage({ mode }: { mode?: 'history' }) {
  const { id } = useParams();
  const navigate = useNavigate();
  const [company, setCompany] = useState<CompanyDetails | null>(null);
  const [consultations, setConsultations] = useState<FiscalConsultation[]>([]);
  const [issues, setIssues] = useState<FiscalIssue[]>([]);
  const [audit, setAudit] = useState<CompanyAudit | null>(null);
  const [team, setTeam] = useState<OrganizationUser[]>([]);
  const [featureFlags, setFeatureFlags] = useState<FeatureFlags | null>(null);
  const [activeTab, setActiveTab] = useState<'overview' | 'audit' | 'history'>(mode === 'history' ? 'history' : 'overview');
  const [loading, setLoading] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [downloadingReport, setDownloadingReport] = useState(false);
  const [error, setError] = useState('');

  async function load() {
    if (!id) return;
    try {
      const [companyData, consultationData, issueData, auditData] = await Promise.all([
        api<CompanyDetails>(`/api/companies/${id}`),
        api<FiscalConsultation[]>(`/api/companies/${id}/consultations`),
        api<FiscalIssue[]>(`/api/companies/${id}/issues`),
        api<CompanyAudit>(`/api/companies/${id}/audit`)
      ]);
      setCompany(companyData);
      setConsultations(consultationData);
      setIssues(issueData);
      setAudit(auditData);
      api<OrganizationUser[]>('/api/users').then(setTeam).catch(() => setTeam([]));
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Erro ao carregar empresa');
    }
  }

  useEffect(() => {
    load();
  }, [id]);

  useEffect(() => {
    api<FeatureFlags>('/api/features')
      .then(setFeatureFlags)
      .catch(() => setFeatureFlags({ allowManualConsultations: false }));
  }, []);

  async function downloadAuditReport() {
    if (!id || !company) return;
    setDownloadingReport(true);
    try {
      await downloadApiFile(`/api/companies/${id}/audit/report`, `auditoria-fiscal-${company.cnpj}.pdf`);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Erro ao gerar relatório em PDF');
    } finally {
      setDownloadingReport(false);
    }
  }

  async function consult() {
    if (!id) return;
    setLoading(true);
    try {
      await api(`/api/companies/${id}/consultations`, { method: 'POST' });
      await load();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Erro ao consultar CNPJ');
    } finally {
      setLoading(false);
    }
  }

  async function deleteCompany() {
    if (!id || !company) return;
    const confirmed = window.confirm(`Remover "${company.legalName}" da carteira? O histórico de consultas, pendências e alertas vinculados a este CNPJ também será removido.`);
    if (!confirmed) return;

    setDeleting(true);
    try {
      await api(`/api/companies/${id}`, { method: 'DELETE' });
      navigate('/app/empresas');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Erro ao remover empresa da carteira');
    } finally {
      setDeleting(false);
    }
  }

  const meta = fiscalStatusMeta(company?.fiscalStatus);
  const sortedIssues = [...issues].sort((a, b) => severityRank(b.severity) - severityRank(a.severity));
  const mainInsight = company ? buildExpertInsight(company, sortedIssues) : null;

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <Link to="/app/empresas" className="inline-flex items-center gap-2 text-sm font-semibold text-slate-500 hover:text-fiscal-blue">
            <ArrowLeft size={16} /> Voltar para empresas
          </Link>
          <div className="mt-4 text-xs font-semibold uppercase tracking-wide text-fiscal-blue">Dossiê fiscal da carteira</div>
          <h1 className="mt-1 text-3xl font-bold text-fiscal-navy">{mode === 'history' ? 'Histórico de consultas' : 'Detalhes da empresa'}</h1>
        </div>
        {company && (
          <div className="flex flex-wrap gap-2">
            <Link className="btn-secondary" to={`/app/empresas/${company.id}/editar`}>
              <Pencil size={17} /> Editar empresa
            </Link>
            <button className="btn-secondary text-rose-700 hover:border-rose-300 hover:text-rose-700" onClick={deleteCompany} disabled={deleting}>
              <Trash2 size={17} /> {deleting ? 'Removendo...' : 'Remover da carteira'}
            </button>
            <button
              className={featureFlags?.allowManualConsultations ? 'btn-primary' : 'btn-secondary'}
              onClick={consult}
              disabled={loading || !featureFlags?.allowManualConsultations}
              title={featureFlags?.allowManualConsultations ? 'Executar uma consulta sob demanda' : 'Consultas manuais desativadas pela configuração deste ambiente'}
            >
              <RefreshCw size={18} className={loading ? 'animate-spin' : ''} />
              {loading ? 'Consultando...' : featureFlags?.allowManualConsultations ? 'Executar consulta manual' : 'Consulta manual desativada'}
            </button>
          </div>
        )}
      </div>
      {error && <div className="rounded-md bg-rose-50 p-3 text-sm text-rose-700">{error}</div>}
      {company && (
        <nav className="flex gap-1 border-b border-slate-200" aria-label="Navegação do dossiê da empresa">
          <CompanyTab active={activeTab === 'overview'} onClick={() => setActiveTab('overview')}>Visão geral</CompanyTab>
          <CompanyTab active={activeTab === 'audit'} onClick={() => setActiveTab('audit')}>Auditoria e recomendações</CompanyTab>
          <CompanyTab active={activeTab === 'history'} onClick={() => setActiveTab('history')}>Histórico</CompanyTab>
        </nav>
      )}
      {company && activeTab === 'audit' && audit && (
        <CompanyAuditView audit={audit} team={team} downloading={downloadingReport} onDownload={downloadAuditReport} onRefresh={load} />
      )}
      {activeTab !== 'audit' && (
      <div className="space-y-5">
      {activeTab === 'overview' && company && (
        <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
          <div className="flex flex-wrap items-start justify-between gap-4 border-b border-slate-100 pb-5">
            <div>
              <div className="flex items-center gap-3">
                <div className="inline-flex h-12 w-12 items-center justify-center rounded-md bg-fiscal-mist text-fiscal-blue">
                  <Building2 size={24} />
                </div>
                <div>
                  <h2 className="text-2xl font-bold text-fiscal-navy">{company.legalName}</h2>
                  <p className="text-sm text-slate-500">{company.tradeName || 'Sem nome fantasia'} - {formatCnpj(company.cnpj)}</p>
                </div>
              </div>
            </div>
            <span className="inline-flex items-center gap-2 rounded-md bg-slate-50 px-3 py-2 text-sm">
              <span className={`status-dot ${meta.color}`} /> {meta.label}
            </span>
          </div>
          <div className="mt-5 grid gap-3 md:grid-cols-4">
            <Info label="Responsável" value={company.responsibleName || '-'} />
            <Info label="E-mail" value={company.email || '-'} />
            <Info label="Telefone" value={company.phone || '-'} />
            <Info label="Pendências abertas" value={String(company.openIssues)} />
          </div>
          <div className="mt-4 grid gap-3 md:grid-cols-4">
            <Info label="Situação cadastral" value={company.registrationStatus || 'Não consultada'} />
            <Info label="Simples Nacional" value={company.isSimplesOption == null ? 'Não informado' : company.isSimplesOption ? 'Optante' : 'Não optante'} />
            <Info label="MEI" value={company.isMeiOption == null ? 'Não informado' : company.isMeiOption ? 'Optante' : 'Não optante'} />
            <div className="rounded-md bg-slate-50 p-3">
              <div className="text-xs uppercase text-slate-500">Score de risco</div>
              <div className={`mt-1 inline-flex rounded-md px-2 py-1 text-sm font-semibold ${riskClass(company.riskLevel)}`}>{company.riskLevel} {company.riskScore}</div>
            </div>
          </div>
          <div className="mt-4 grid gap-3 md:grid-cols-2">
            <Info label="CNAE principal" value={company.mainCnaeCode ? `${company.mainCnaeCode} - ${company.mainCnaeDescription || ''}` : '-'} />
            <Info label="Endereço público" value={company.publicAddress || '-'} />
          </div>
          <div className="mt-4 grid gap-3 md:grid-cols-2">
            <Info label="Segmento operacional" value={operationalSegmentLabel(company.operationalSegment)} />
            <Info label="Perfil fiscal monitorado" value={company.fiscalProfile || 'Não classificado'} />
          </div>
          {company.riskSummary && <p className="mt-4 rounded-md bg-blue-50 p-3 text-sm text-fiscal-navy">{company.riskSummary}</p>}
          <div className="mt-4 grid gap-3 md:grid-cols-4">
            <Coverage icon={FileCheck2} title="Dados públicos" status={company.publicDataSource ? 'Atualizados' : 'Aguardando consulta'} description={company.publicDataSource ? `${company.publicDataSource} - ${company.publicDataUpdatedAt ? new Date(company.publicDataUpdatedAt).toLocaleString('pt-BR') : ''}` : 'Execute a consulta para consolidar a fonte.'} />
            <Coverage icon={ShieldCheck} title="Enquadramento" status={company.isSimplesOption ? 'Simples confirmado' : company.isSimplesOption === false ? 'Revisar enquadramento' : 'Não informado'} description="Indicador público usado para priorizar revisão da carteira." />
            <Coverage icon={AlertTriangle} title="Priorização" status={`${company.riskLevel} ${company.riskScore}`} description="Score calculado a partir dos sinais encontrados." />
            <Coverage icon={Lightbulb} title="Orientação" status={issues.length > 0 ? `${issues.length} ações` : 'Sem ação pendente'} description="Recomendações ficam registradas para a equipe contábil." />
          </div>
        </section>
      )}

      {activeTab === 'overview' && company && mainInsight && (
        <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <div>
              <h2 className="flex items-center gap-2 font-semibold text-fiscal-navy"><BriefcaseBusiness size={18} /> Leitura para o contador</h2>
              <p className="mt-1 text-sm text-slate-500">O FiscalGuard transforma sinais cadastrais em uma fila objetiva de atendimento.</p>
            </div>
            <span className={`rounded-md px-3 py-1 text-sm font-semibold ${riskClass(company.riskLevel)}`}>{company.riskLevel} {company.riskScore}</span>
          </div>
          <div className="mt-4 grid gap-3 md:grid-cols-3">
            <DecisionCard title="O que foi detectado" value={mainInsight.detected} />
            <DecisionCard title="Por que isso importa" value={mainInsight.impact} />
            <DecisionCard title="Proxima melhor acao" value={mainInsight.action} />
          </div>
        </section>
      )}

      {activeTab === 'overview' && <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <h2 className="flex items-center gap-2 font-semibold text-fiscal-navy"><Siren size={18} /> Alertas que o FiscalGuard monitora</h2>
        <div className="mt-3 grid gap-3 md:grid-cols-5">
          <AlertType title="Situacao cadastral critica" description="Baixada, inapta, suspensa ou situacao especial." />
          <AlertType title="Enquadramento no Simples" description="Nao optante, MEI ou sinal que tira o cliente do perfil esperado." />
          <AlertType title="CNAE e dados cadastrais" description="CNAE ausente, dados incompletos e divergencias cadastrais." />
          <AlertType title="Falha de fonte externa" description="Erro ou indisponibilidade da consulta, preservado no historico." />
          <AlertType title="Reincidencia" description="Pendencia resolvida que reaparece em nova verificacao." />
        </div>
      </section>}

      {activeTab === 'history' && <section className="rounded-md border border-slate-200 bg-white p-5">
        <h2 className="mb-3 flex items-center gap-2 font-semibold text-fiscal-navy"><Clock size={18} /> Consultas fiscais</h2>
        <div className="space-y-2">
          {consultations.length === 0 && <p className="text-sm text-slate-500">Nenhuma consulta registrada.</p>}
          {consultations.map((consultation) => {
            const status = fiscalStatusMeta(consultation.normalizedStatus);
            return (
              <div key={consultation.id} className="flex flex-wrap items-center justify-between gap-2 rounded-md bg-slate-50 p-3 text-sm">
                <span><span className={`status-dot ${status.color}`} /> <span className="ml-2">{status.label}</span></span>
                <span>{consultation.provider} - {consultation.durationMs}ms</span>
                <span className="text-slate-500">{new Date(consultation.createdAt).toLocaleString()}</span>
              </div>
            );
          })}
        </div>
      </section>}

      {activeTab === 'history' && <section className="rounded-md border border-slate-200 bg-white p-5">
        <h2 className="mb-3 flex items-center gap-2 font-semibold text-fiscal-navy"><AlertTriangle size={18} /> Pendencias da empresa</h2>
        <div className="space-y-2">
          {issues.length === 0 && <p className="text-sm text-slate-500">Nenhuma pendencia encontrada.</p>}
          {issues.map((issue) => (
            <div key={issue.id} className="rounded-md bg-slate-50 p-3 text-sm">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <strong className="text-fiscal-ink">{issue.title}</strong>
                <span className={`rounded-md px-2 py-1 text-xs font-semibold ${severityClass(issue.severity)}`}>{issue.severity}</span>
              </div>
              <p className="mt-2 text-slate-600">{issue.description}</p>
              <div className="mt-3 grid gap-2 md:grid-cols-3">
                <IssueSignal label="Tipo de alerta" value={issueTypeLabel(issue.type)} />
                <IssueSignal label="Impacto pratico" value={issueImpact(issue)} />
                <IssueSignal label="Diferencial" value="Priorizacao automatica com historico e acao sugerida." />
              </div>
              {issue.recommendation && <p className="mt-2 rounded-md bg-white p-3 text-slate-600"><strong>Acao sugerida:</strong> {issue.recommendation}</p>}
              <p className="mt-1 text-slate-500">Status {issue.status} - detectada em {new Date(issue.detectedAt).toLocaleString()}</p>
              <p className="mt-1 text-xs text-slate-400">{issue.evidenceType}</p>
            </div>
          ))}
        </div>
      </section>}
      </div>
      )}
    </div>
  );
}

function Info({ label, value }: { label: string; value: string }) {
  return (
    <div className="min-w-0 rounded-md bg-slate-50 p-3">
      <div className="text-xs uppercase text-slate-500">{label}</div>
      <div className="mt-1 break-words font-medium text-fiscal-ink">{value}</div>
    </div>
  );
}

function CompanyTab({ active, onClick, children }: { active: boolean; onClick: () => void; children: string }) {
  return (
    <button
      type="button"
      onClick={onClick}
      className={`border-b-2 px-4 py-3 text-sm font-semibold transition ${active ? 'border-fiscal-blue text-fiscal-navy' : 'border-transparent text-slate-500 hover:text-fiscal-navy'}`}
      aria-current={active ? 'page' : undefined}
    >
      {children}
    </button>
  );
}

function CompanyAuditView({ audit, team, downloading, onDownload, onRefresh }: { audit: CompanyAudit; team: OrganizationUser[]; downloading: boolean; onDownload: () => void; onRefresh: () => Promise<void> }) {
  const [expandedCase, setExpandedCase] = useState<string | null>(null);
  const [histories, setHistories] = useState<Record<string, import('../../types/api').FiscalIssueDetails>>({});
  const [savingCase, setSavingCase] = useState<string | null>(null);
  const [caseError, setCaseError] = useState('');

  async function openCase(caseId: string) {
    const nextId = expandedCase === caseId ? null : caseId;
    setExpandedCase(nextId);
    setCaseError('');
    if (nextId && !histories[nextId]) {
      try {
        const detail = await api<import('../../types/api').FiscalIssueDetails>(`/api/issues/${nextId}`);
        setHistories(current => ({ ...current, [nextId]: detail }));
      } catch (err) {
        setCaseError(err instanceof Error ? err.message : 'Não foi possível carregar o histórico deste caso.');
      }
    }
  }

  async function saveCase(caseItem: CompanyAudit['cases'][number], form: HTMLFormElement) {
    const data = new FormData(form);
    setSavingCase(caseItem.id);
    setCaseError('');
    try {
      const dueValue = String(data.get('dueAt') || '');
      const result = await api<import('../../types/api').FiscalIssueDetails>(`/api/issues/${caseItem.id}/case`, {
        method: 'PATCH',
        body: JSON.stringify({
          status: data.get('status'),
          assignedToUserId: data.get('assignedToUserId') || null,
          dueAt: dueValue ? new Date(`${dueValue}T23:59:00`).toISOString() : null,
          decision: data.get('decision') || null,
          notes: data.get('notes') || null
        })
      });
      setHistories(current => ({ ...current, [caseItem.id]: result }));
      await onRefresh();
    } catch (err) {
      setCaseError(err instanceof Error ? err.message : 'Não foi possível salvar o acompanhamento.');
    } finally {
      setSavingCase(null);
    }
  }

  return (
    <div className="space-y-5">
      <section className="flex flex-wrap items-start justify-between gap-4 rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <div>
          <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-fiscal-blue">
            <ClipboardCheck size={15} /> Parecer individual de conformidade
          </div>
          <h2 className="mt-2 text-xl font-bold text-fiscal-navy">Auditoria fiscal e plano de ação</h2>
          <p className="mt-1 max-w-3xl text-sm leading-6 text-slate-500">Leitura consolidada dos dados públicos, pendências registradas e publicações oficiais relacionadas ao perfil desta empresa.</p>
        </div>
        <button type="button" className="btn-primary" onClick={onDownload} disabled={downloading}>
          <Download size={17} /> {downloading ? 'Preparando PDF...' : 'Baixar relatório PDF'}
        </button>
      </section>

      <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <div>
            <h3 className="font-semibold text-fiscal-navy">Casos e decisões registradas</h3>
            <p className="mt-1 text-sm text-slate-500">Atribua responsáveis e prazos, documente decisões e consulte o histórico de cada sinal.</p>
          </div>
          <span className="rounded-md bg-slate-100 px-3 py-1 text-xs font-semibold text-slate-600">{audit.cases.length} casos</span>
        </div>
        {caseError && <div className="mt-3 rounded-md bg-rose-50 p-3 text-sm text-rose-700">{caseError}</div>}
        {audit.cases.length === 0 ? (
          <p className="mt-4 rounded-md bg-emerald-50 p-4 text-sm text-emerald-800">Nenhum caso foi gerado para esta empresa. Novos sinais encontrados nas verificações serão registrados aqui.</p>
        ) : (
          <div className="mt-4 space-y-3">
            {audit.cases.map(caseItem => {
              const history = histories[caseItem.id]?.history ?? [];
              return <article key={caseItem.id} className="overflow-hidden rounded-md border border-slate-200">
                <button type="button" onClick={() => openCase(caseItem.id)} className="flex w-full flex-wrap items-center justify-between gap-3 p-4 text-left hover:bg-slate-50">
                  <span><strong className="block text-sm text-fiscal-ink">{caseItem.title}</strong><span className="mt-1 block text-xs text-slate-500">Detectado em {new Date(caseItem.detectedAt).toLocaleString('pt-BR')}</span></span>
                  <span className="flex items-center gap-2"><span className={`rounded-md px-2 py-1 text-xs font-semibold ${severityClass(caseItem.severity)}`}>{caseItem.severity}</span><span className="text-xs font-semibold text-slate-600">{issueStatusLabel(caseItem.status)}</span></span>
                </button>
                <div className="grid gap-2 border-t border-slate-100 bg-slate-50 px-4 py-3 text-xs text-slate-600 md:grid-cols-3">
                  <span>Responsável: <strong>{caseItem.assignedToName || 'Não atribuído'}</strong></span>
                  <span>Prazo: <strong>{caseItem.dueAt ? new Date(caseItem.dueAt).toLocaleDateString('pt-BR') : 'Não definido'}</strong></span>
                  <span>Decisão: <strong>{caseItem.decision || 'Pendente de análise'}</strong></span>
                </div>
                {expandedCase === caseItem.id && <div className="space-y-4 border-t border-slate-200 p-4">
                  <form onSubmit={event => { event.preventDefault(); void saveCase(caseItem, event.currentTarget); }} className="grid gap-3 md:grid-cols-2">
                    <label className="field-label">Status<select name="status" defaultValue={caseItem.status} className="field-input mt-1"><option value="Open">Aberto</option><option value="InReview">Em análise</option><option value="Reopened">Reaberto</option><option value="Resolved">Concluído</option><option value="Ignored">Desconsiderado</option></select></label>
                    <label className="field-label">Responsável<select name="assignedToUserId" defaultValue={caseItem.assignedToUserId || ''} className="field-input mt-1"><option value="">Sem responsável</option>{team.filter(member => member.isActive).map(member => <option key={member.userId} value={member.userId}>{member.name}</option>)}</select></label>
                    <label className="field-label">Prazo<input name="dueAt" type="date" defaultValue={dateInputValue(caseItem.dueAt)} className="field-input mt-1" /></label>
                    <label className="field-label md:col-span-2">Decisão profissional<textarea name="decision" defaultValue={caseItem.decision || ''} maxLength={2000} rows={2} placeholder="Registre a conclusão, validação feita e fundamento para encerramento." className="field-input mt-1" /></label>
                    <label className="field-label md:col-span-2">Anotação de acompanhamento<textarea name="notes" defaultValue={caseItem.notes || ''} maxLength={4000} rows={2} placeholder="Contexto, contato com o cliente ou próximos passos." className="field-input mt-1" /></label>
                    <div className="flex flex-wrap items-center justify-between gap-3 md:col-span-2"><button className="btn-primary" disabled={savingCase === caseItem.id}>{savingCase === caseItem.id ? 'Salvando...' : 'Salvar acompanhamento'}</button><span className="text-xs text-slate-500">Conclusão e desconsideração exigem uma decisão registrada.</span></div>
                  </form>
                  <div className="border-t border-slate-100 pt-3">
                    <h4 className="text-sm font-semibold text-fiscal-navy">Histórico de auditoria</h4>
                    {history.length ? <ol className="mt-3 space-y-3">{history.map(entry => <li key={entry.id} className="border-l-2 border-blue-200 pl-3"><p className="text-xs font-semibold text-slate-700">{caseActionLabel(entry.action)} · {new Date(entry.createdAt).toLocaleString('pt-BR')}</p><p className="mt-1 text-xs text-slate-600">{auditChangeSummary(entry)}</p><p className="mt-1 text-xs text-slate-500">{entry.actorName || 'Rotina automática'}{entry.notes ? ` — ${entry.notes}` : ''}</p></li>)}</ol> : <p className="mt-2 text-xs text-slate-500">{histories[caseItem.id] ? 'Ainda não há alterações manuais registradas.' : 'Carregando histórico…'}</p>}
                  </div>
                </div>}
              </article>;
            })}
          </div>
        )}
      </section>

      <section className="grid gap-3 md:grid-cols-4">
        <AuditFact label="Conformidade" value={audit.complianceStatus} tone={audit.complianceStatus} />
        <AuditFact label="Score de risco" value={`${audit.riskLevel} ${audit.riskScore}/100`} tone={audit.riskLevel} />
        <AuditFact label="Pendências abertas" value={String(audit.openIssues)} />
        <AuditFact label="Sinais regulatórios" value={String(audit.regulatorySignals)} />
      </section>

      <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <h3 className="flex items-center gap-2 font-semibold text-fiscal-navy"><CheckCircle2 size={18} className="text-fiscal-blue" /> Leitura de conformidade</h3>
        <p className="mt-3 text-sm leading-7 text-slate-600">{audit.complianceSummary}</p>
        <div className="mt-4 grid gap-3 md:grid-cols-3">
          <Info label="Situação cadastral pública" value={audit.registrationStatus || 'Não consultada'} />
          <Info label="Simples Nacional" value={publicOption(audit.isSimplesOption)} />
          <Info label="MEI" value={publicOption(audit.isMeiOption)} />
          <Info label="CNAE principal" value={audit.mainCnaeCode ? `${audit.mainCnaeCode} - ${audit.mainCnaeDescription || ''}` : 'Não informado'} />
          <Info label="Segmento operacional" value={operationalSegmentLabel(audit.operationalSegment)} />
          <Info label="Última consulta" value={audit.lastConsultedAt ? new Date(audit.lastConsultedAt).toLocaleString('pt-BR') : 'Sem consulta registrada'} />
        </div>
      </section>

      <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h3 className="font-semibold text-fiscal-navy">Plano de ação recomendado</h3>
            <p className="mt-1 text-sm text-slate-500">Cada recomendação apresenta o sinal que a originou e a providência sugerida.</p>
          </div>
          <span className="rounded-md bg-blue-50 px-3 py-1 text-xs font-semibold text-fiscal-blue">{audit.recommendations.length} recomendações</span>
        </div>
        <p className="mt-4 rounded-md border-l-4 border-fiscal-blue bg-blue-50 p-4 text-sm font-semibold leading-6 text-fiscal-navy">Próxima ação prioritária: {audit.nextAction}</p>
        {audit.recommendations.length === 0 ? (
          <p className="mt-4 text-sm text-slate-500">Não há recomendações registradas para esta empresa.</p>
        ) : (
          <div className="mt-4 space-y-3">
            {audit.recommendations.map((recommendation, index) => (
              <article key={`${recommendation.title}-${index}`} className="rounded-md border border-slate-200 p-4">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h4 className="font-semibold text-fiscal-ink">{recommendation.title}</h4>
                  <span className={`rounded-md px-2 py-1 text-xs font-semibold ${recommendationPriorityClass(recommendation.priority)}`}>{recommendation.priority}</span>
                </div>
                <p className="mt-2 text-sm leading-6 text-slate-600">{recommendation.description}</p>
                <div className="mt-3 grid gap-3 md:grid-cols-2">
                  <div className="rounded-md bg-slate-50 p-3">
                    <div className="text-xs font-semibold uppercase text-slate-500">Providência sugerida</div>
                    <p className="mt-1 text-sm leading-6 text-fiscal-ink">{recommendation.suggestedAction}</p>
                  </div>
                  <div className="rounded-md bg-slate-50 p-3">
                    <div className="text-xs font-semibold uppercase text-slate-500">Base da recomendação</div>
                    <p className="mt-1 text-sm leading-6 text-fiscal-ink">{recommendation.evidence}</p>
                    <p className="mt-1 text-xs text-slate-500">Origem: {recommendation.source}</p>
                    {recommendation.sourceUrl && <a className="mt-2 inline-flex text-xs font-semibold text-fiscal-blue hover:underline" href={recommendation.sourceUrl} target="_blank" rel="noreferrer">Consultar publicação oficial</a>}
                  </div>
                </div>
              </article>
            ))}
          </div>
        )}
      </section>

      <p className="text-xs leading-5 text-slate-500">Os dados de enquadramento são indicadores públicos. Débitos, DAS em aberto e pendências que exigem autenticação não são inferidos como inexistentes; valide-os nos canais oficiais.</p>
    </div>
  );
}

function issueStatusLabel(status: string) {
  return ({ Open: 'Aberto', InReview: 'Em análise', Resolved: 'Concluído', Ignored: 'Desconsiderado', Reopened: 'Reaberto' } as Record<string, string>)[status] || status;
}

function caseActionLabel(action: string) {
  return ({ status_changed: 'Status atualizado', assignee_changed: 'Responsável atualizado', deadline_changed: 'Prazo atualizado', decision_recorded: 'Decisão registrada', note_added: 'Anotação adicionada', system_resolved: 'Sinal resolvido pela consulta', system_reopened: 'Sinal reaberto pela consulta' } as Record<string, string>)[action] || action;
}

function auditChangeSummary(entry: import('../../types/api').FiscalIssueHistory) {
  const changes = [];
  if (entry.previousStatus !== entry.newStatus) changes.push(`${issueStatusLabel(entry.previousStatus)} → ${issueStatusLabel(entry.newStatus)}`);
  if (entry.previousAssigneeUserId !== entry.newAssigneeUserId) changes.push(`Responsável: ${entry.previousAssigneeName || 'não atribuído'} → ${entry.newAssigneeName || 'não atribuído'}`);
  if (entry.previousDueAt !== entry.newDueAt) changes.push(`Prazo: ${entry.previousDueAt ? new Date(entry.previousDueAt).toLocaleDateString('pt-BR') : 'não definido'} → ${entry.newDueAt ? new Date(entry.newDueAt).toLocaleDateString('pt-BR') : 'não definido'}`);
  if (entry.previousDecision !== entry.newDecision && entry.newDecision) changes.push(`Decisão: ${entry.newDecision}`);
  return changes.join(' · ') || 'Anotação atualizada.';
}

function dateInputValue(value?: string) {
  if (!value) return '';
  const date = new Date(value);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

function AuditFact({ label, value, tone }: { label: string; value: string; tone?: string }) {
  const toneClass = tone === 'Crítico' || tone === 'Critico' || tone === 'Critical' ? 'text-rose-700' :
    tone === 'Atenção' || tone === 'Attention' || tone === 'Alto' ? 'text-amber-700' :
      tone === 'Conforme' || tone === 'Regular' || tone === 'Baixo' ? 'text-emerald-700' : 'text-fiscal-navy';
  return (
    <div className="rounded-md border border-slate-200 bg-white p-4 shadow-sm">
      <div className="text-xs font-semibold uppercase text-slate-500">{label}</div>
      <div className={`mt-2 text-xl font-bold ${toneClass}`}>{value}</div>
    </div>
  );
}

function publicOption(value?: boolean) {
  if (value === true) return 'Optante (indicador público)';
  if (value === false) return 'Não optante (indicador público)';
  return 'Não informado';
}

function recommendationPriorityClass(priority: string) {
  if (priority === 'Crítica') return 'bg-rose-50 text-rose-700';
  if (priority === 'Alta') return 'bg-orange-50 text-orange-700';
  if (priority === 'Média') return 'bg-amber-50 text-amber-700';
  return 'bg-emerald-50 text-emerald-700';
}

function Coverage({ icon: Icon, title, status, description }: { icon: typeof FileCheck2; title: string; status: string; description: string }) {
  return (
    <div className="rounded-md border border-slate-200 bg-white p-3">
      <Icon className="text-fiscal-blue" size={18} />
      <div className="mt-2 text-xs uppercase text-slate-500">{title}</div>
      <div className="mt-1 font-semibold text-fiscal-ink">{status}</div>
      <p className="mt-1 text-xs text-slate-500">{description}</p>
    </div>
  );
}

function DecisionCard({ title, value }: { title: string; value: string }) {
  return (
    <div className="rounded-md bg-slate-50 p-4">
      <div className="text-xs uppercase text-slate-500">{title}</div>
      <p className="mt-2 text-sm font-medium leading-6 text-fiscal-ink">{value}</p>
    </div>
  );
}

function AlertType({ title, description }: { title: string; description: string }) {
  return (
    <div className="rounded-md bg-slate-50 p-3">
      <div className="text-sm font-semibold text-fiscal-ink">{title}</div>
      <p className="mt-1 text-xs leading-5 text-slate-500">{description}</p>
    </div>
  );
}

function IssueSignal({ label, value }: { label: string; value: string }) {
  return (
    <div className="rounded-md bg-white p-3">
      <div className="text-xs uppercase text-slate-500">{label}</div>
      <div className="mt-1 text-sm font-medium text-fiscal-ink">{value}</div>
    </div>
  );
}

function buildExpertInsight(company: CompanyDetails, issues: FiscalIssue[]) {
  const primary = issues[0];
  if (!primary) {
    return {
      detected: 'Nenhuma pendencia aberta apos a ultima consulta.',
      impact: 'A equipe pode manter o cliente na rotina normal e usar o historico como evidencia de acompanhamento.',
      action: 'Manter monitoramento automatico e revisar novamente conforme a frequencia configurada.'
    };
  }

  return {
    detected: primary.title,
    impact: issueImpact(primary),
    action: primary.recommendation || company.riskSummary || 'Priorizar revisao pelo responsavel contabil.'
  };
}

function issueImpact(issue: FiscalIssue) {
  const type = String(issue.type);
  const text = `${issue.title} ${issue.description}`.toLowerCase();
  if (type.includes('Registration') || text.includes('baixada') || text.includes('inapta') || text.includes('suspensa')) {
    return 'Evita manter na rotina ativa um CNPJ com situacao cadastral que pode impedir operacoes, emissao e entregas.';
  }
  if (type.includes('Simples') || text.includes('simples')) {
    return 'Ajuda a separar clientes que exigem revisao de regime antes da apuracao e comunicacao ao cliente.';
  }
  if (type.includes('Integration')) {
    return 'Mostra que a fonte externa falhou e impede que a equipe confunda ausencia de dado com regularidade.';
  }
  if (type.includes('MissingFiling')) {
    return 'Transforma obrigacao pendente em tarefa visivel, com responsavel e historico para acompanhamento.';
  }
  return 'Converte um sinal disperso em prioridade operacional para a equipe contabil.';
}

function issueTypeLabel(type: string) {
  const value = String(type);
  if (value.includes('Registration')) return 'Situacao cadastral';
  if (value.includes('Simples')) return 'Enquadramento no Simples';
  if (value.includes('Integration')) return 'Fonte externa';
  if (value.includes('MissingFiling')) return 'Obrigacao acessoria';
  if (value.includes('TaxDebt')) return 'Pendencia fiscal';
  return 'Sinal de risco';
}

function severityRank(severity: unknown) {
  const value = String(severity);
  if (value === '4' || value === 'Critical') return 4;
  if (value === '3' || value === 'High') return 3;
  if (value === '2' || value === 'Medium') return 2;
  if (value === '1' || value === 'Low') return 1;
  return 0;
}

function formatCnpj(value: string) {
  const digits = value.replace(/\D/g, '');
  if (digits.length !== 14) return value;
  return `${digits.slice(0, 2)}.${digits.slice(2, 5)}.${digits.slice(5, 8)}/${digits.slice(8, 12)}-${digits.slice(12)}`;
}

function operationalSegmentLabel(value?: string) {
  const labels: Record<string, string> = {
    'comercio-varejo': 'Comércio / varejo',
    servicos: 'Serviços',
    industria: 'Indústria',
    'transporte-logistica': 'Transporte / logística',
    saude: 'Saúde',
    educacao: 'Educação',
    tecnologia: 'Tecnologia',
    construcao: 'Construção',
    alimentacao: 'Alimentação'
  };
  return value ? labels[value] ?? value : 'Não classificado';
}
