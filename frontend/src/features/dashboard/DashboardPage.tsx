import { AlertTriangle, Building2, Download, Newspaper, ShieldAlert } from 'lucide-react';
import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../services/api';
import { MonthlyActivityChart, PolarDistributionChart } from '../../components/AnalyticsCharts';
import type { DashboardSummary, RegulatoryRadarSummary } from '../../types/api';
import { fiscalStatusMeta, impactLabel, riskClass, riskLabel } from '../../utils/status';

const monthSeries = [
  { key: 'consultations' as const, label: 'Consultas', color: '#4f83d1' },
  { key: 'newIssues' as const, label: 'Novos alertas', color: '#eaa43a' },
  { key: 'resolvedIssues' as const, label: 'Resolvidos', color: '#55a77a' },
  { key: 'regulatoryAssociations' as const, label: 'Matérias relacionadas', color: '#8b72c8' }
];

export function DashboardPage() {
  const [data, setData] = useState<DashboardSummary | null>(null);
  const [radar, setRadar] = useState<RegulatoryRadarSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    api<DashboardSummary>('/api/dashboard')
      .then(response => setData({ ...response, analytics: normalizeAnalytics(response) }))
      .catch((err) => setError(err.message))
      .finally(() => setLoading(false));
    api<RegulatoryRadarSummary>('/api/regulatory-radar')
      .then(setRadar)
      .catch(() => setRadar(null));
  }, []);

  function downloadReport() {
    if (!data) return;
    const rows = [
      ['Indicador', 'Valor'],
      ['CNPJs monitorados', data.totalCompanies],
      ['Empresas regulares', data.regularCompanies],
      ['Empresas em atenção', data.attentionCompanies],
      ['Empresas irregulares', data.irregularCompanies],
      ['Pendências abertas', data.analytics.openIssues + data.analytics.inReviewIssues + data.analytics.reopenedIssues],
      ['Pendências resolvidas', data.analytics.resolvedIssues],
      ['Pendências desconsideradas', data.analytics.ignoredIssues],
      ['Matérias únicas relacionadas por empresa', data.analytics.uniqueRegulatoryMatters],
      ['Vínculos únicos entre matéria e empresa', data.analytics.uniqueCompanyMatterAssociations],
      ['Execuções do radar', data.analytics.regulatoryExecutions],
      [],
      ['Mês', 'Consultas', 'Novos alertas', 'Alertas resolvidos', 'Associações ao radar', 'Execuções do radar'],
      ...data.analytics.monthlyActivity.map(item => [
        `${String(item.month).padStart(2, '0')}/${item.year}`,
        item.consultations,
        item.newIssues,
        item.resolvedIssues,
        item.regulatoryAssociations,
        item.regulatoryExecutions
      ])
    ];
    const csv = `\uFEFF${rows.map(row => row.map(value => `"${String(value ?? '').replace(/"/g, '""')}"`).join(';')).join('\r\n')}`;
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = 'fiscalguard-visao-geral.csv';
    anchor.click();
    URL.revokeObjectURL(url);
  }

  if (loading) {
    return <div className="rounded-md border border-slate-200 bg-white p-5 text-sm text-slate-600">Carregando indicadores da carteira…</div>;
  }

  if (error || !data) {
    return <div className="rounded-md border border-rose-200 bg-rose-50 p-5 text-sm text-rose-700">Não foi possível carregar o dashboard. {error}</div>;
  }

  const unclassified = Math.max(0, data.totalCompanies - data.regularCompanies - data.attentionCompanies - data.irregularCompanies - data.notConsultedCompanies - data.queryErrorCompanies);
  const totalOpen = data.analytics.openIssues + data.analytics.inReviewIssues + data.analytics.reopenedIssues;

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-2xl font-bold text-fiscal-navy">Visão geral da carteira</h1>
          <p className="mt-1 text-sm text-slate-500">Riscos, pendências e atividade de monitoramento do escritório.</p>
        </div>
        <button className="btn-secondary" onClick={downloadReport}><Download size={16} /> Exportar relatório CSV</button>
      </div>

      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
        <Metric icon={Building2} label="CNPJs monitorados" value={`${data.totalCompanies}/${data.cnpjLimit}`} />
        <Metric icon={ShieldAlert} label="Risco alto ou crítico" value={data.highRiskCompanies + data.criticalRiskCompanies} />
        <Metric icon={AlertTriangle} label="Pendências em acompanhamento" value={totalOpen} />
        <Metric icon={Newspaper} label="Matérias oficiais relacionadas" value={data.analytics.uniqueRegulatoryMatters} />
      </div>

      <section className="grid gap-4 xl:grid-cols-2">
        <Panel title="Situação cadastral da carteira" caption={`${data.totalCompanies} empresas ativas`}>
          <PolarDistributionChart totalLabel="Empresas" segments={[
            { label: 'Regular', value: data.regularCompanies, color: '#55a77a' },
            { label: 'Em atenção', value: data.attentionCompanies, color: '#eaa43a' },
            { label: 'Irregular', value: data.irregularCompanies, color: '#d34e5e' },
            { label: 'Não consultada', value: data.notConsultedCompanies, color: '#94a3b8' },
            { label: 'Falha na consulta', value: data.queryErrorCompanies, color: '#8b72c8' },
            { label: 'Outros estados', value: unclassified, color: '#cbd5e1' }
          ]} />
        </Panel>
        <Panel title="Acompanhamento das pendências" caption={`${totalOpen} ainda exigem atenção`}>
          <PolarDistributionChart totalLabel="Pendências" segments={[
            { label: 'Abertas', value: data.analytics.openIssues, color: '#d34e5e' },
            { label: 'Em análise', value: data.analytics.inReviewIssues, color: '#eaa43a' },
            { label: 'Reabertas', value: data.analytics.reopenedIssues, color: '#d97742' },
            { label: 'Resolvidas', value: data.analytics.resolvedIssues, color: '#55a77a' },
            { label: 'Desconsideradas', value: data.analytics.ignoredIssues, color: '#94a3b8' }
          ]} />
          <p className="mt-3 text-xs text-slate-500">Pendências agrupadas pelo status atual registrado no sistema.</p>
        </Panel>
      </section>

      <Panel title="Atividade nos últimos seis meses" caption="Consultas, alertas e matérias registradas por mês">
        <MonthlyActivityChart months={data.analytics.monthlyActivity} series={monthSeries} label="Atividade mensal de consultas, alertas e radar regulatório" />
      </Panel>

      <section className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <CompactMetric label="Consultas concluídas" value={data.analytics.successfulConsultations} detail="Nos últimos seis meses" tone="green" />
        <CompactMetric label="Falhas de consulta" value={data.analytics.failedConsultations} detail="Nos últimos seis meses" tone="amber" />
        <CompactMetric label="Execuções do radar" value={data.analytics.regulatoryExecutions} detail="No histórico do escritório" tone="blue" />
        <CompactMetric label="Vínculos matéria-empresa" value={data.analytics.uniqueCompanyMatterAssociations} detail="Associações distintas registradas" tone="blue" />
        <CompactMetric label="Dados públicos atualizados" value={`${data.companiesWithPublicData}/${data.totalCompanies}`} detail="Empresas com consulta pública registrada" tone="blue" />
      </section>

      <Panel title="Empresas que pedem prioridade" caption="Ordenadas pelo score de risco">
        <div className="space-y-2">
          {data.topRiskCompanies.length === 0 && <p className="text-sm text-slate-500">Nenhuma empresa cadastrada na carteira.</p>}
          {data.topRiskCompanies.map(company => {
            const status = fiscalStatusMeta(company.fiscalStatus);
            return <Link key={company.id} to={`/app/empresas/${company.id}`} className="flex flex-wrap items-center justify-between gap-3 rounded-md bg-slate-50 p-3 text-sm hover:bg-slate-100">
              <span className="min-w-48 flex-1 font-semibold text-fiscal-navy">{company.legalName}<span className="mt-1 block text-xs font-normal text-slate-500">{company.cnpj}</span></span>
              <span><span className={`status-dot ${status.color}`} /> <span className="ml-2">{status.label}</span></span>
              <span className={`rounded-md px-2 py-1 text-xs font-semibold ${riskClass(company.riskLevel)}`}>{riskLabel(company.riskLevel)} · {company.riskScore}/100</span>
              <span className="text-slate-500">{company.openIssues} pendências abertas</span>
            </Link>;
          })}
        </div>
      </Panel>

      <section className="grid gap-4 md:grid-cols-3">
        <CompactMetric label="Optantes pelo Simples" value={data.simplesOptInCompanies} detail="Indicador informado por fonte pública" tone="green" />
        <CompactMetric label="Recomendações registradas" value={data.recommendationsGenerated} detail="Associadas a pendências fiscais" tone="blue" />
        <CompactMetric label="Uso do plano" value={`${data.totalCompanies}/${data.cnpjLimit}`} detail={`${data.planName} · ${data.daysRemaining} dias restantes no período de avaliação`} tone="blue" />
      </section>

      {radar?.alerts.length ? <Panel title="Radar regulatório" caption="Publicações recentes que podem afetar a carteira" action={<Link className="text-sm font-semibold text-fiscal-blue hover:underline" to="/app/radar">Abrir radar</Link>}>
        <div className="grid gap-3 md:grid-cols-2">
          {radar.alerts.slice(0, 2).map(alert => <article key={alert.id} className="rounded-md bg-slate-50 p-3">
            <div className="flex flex-wrap items-center gap-2"><span className={`rounded-md px-2 py-1 text-xs font-semibold ${riskClass(alert.impactLevel)}`}>Impacto {impactLabel(alert.impactLevel)}</span><span className="text-xs text-slate-500">{alert.theme}</span></div>
            <h3 className="mt-2 font-semibold text-fiscal-navy">{alert.title}</h3>
            <p className="mt-1 line-clamp-2 text-sm text-slate-600">{alert.businessImpact}</p>
          </article>)}
        </div>
      </Panel> : null}
    </div>
  );
}

function normalizeAnalytics(data: DashboardSummary): DashboardSummary['analytics'] {
  const source = data.analytics;
  return {
    openIssues: source?.openIssues ?? data.openIssues ?? 0,
    inReviewIssues: source?.inReviewIssues ?? 0,
    reopenedIssues: source?.reopenedIssues ?? 0,
    resolvedIssues: source?.resolvedIssues ?? 0,
    ignoredIssues: source?.ignoredIssues ?? 0,
    criticalOpenIssues: source?.criticalOpenIssues ?? 0,
    uniqueRegulatoryMatters: source?.uniqueRegulatoryMatters ?? 0,
    uniqueCompanyMatterAssociations: source?.uniqueCompanyMatterAssociations ?? 0,
    regulatoryExecutions: source?.regulatoryExecutions ?? 0,
    successfulConsultations: source?.successfulConsultations ?? 0,
    failedConsultations: source?.failedConsultations ?? 0,
    monthlyActivity: source?.monthlyActivity ?? []
  };
}

function Panel({ title, caption, action, children }: { title: string; caption?: string; action?: ReactNode; children: ReactNode }) {
  return <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
    <div className="mb-4 flex flex-wrap items-start justify-between gap-3"><div><h2 className="font-semibold text-fiscal-ink">{title}</h2>{caption && <p className="mt-1 text-xs text-slate-500">{caption}</p>}</div>{action}</div>
    {children}
  </section>;
}

function Metric({ icon: Icon, label, value }: { icon: typeof Building2; label: string; value: number | string }) {
  return <div className="rounded-md border border-slate-200 bg-white p-4 shadow-sm"><Icon size={18} className="mb-3 text-fiscal-blue" /><div className="text-2xl font-bold text-fiscal-navy">{value}</div><div className="mt-1 text-sm text-slate-500">{label}</div></div>;
}

function CompactMetric({ label, value, detail, tone }: { label: string; value: number | string; detail: string; tone: 'green' | 'amber' | 'blue' }) {
  const color = tone === 'green' ? 'text-emerald-700' : tone === 'amber' ? 'text-amber-700' : 'text-fiscal-navy';
  return <div className="rounded-md border border-slate-200 bg-white p-4 shadow-sm"><div className="text-xs font-semibold uppercase tracking-wide text-slate-500">{label}</div><div className={`mt-2 text-2xl font-bold ${color}`}>{value}</div><p className="mt-1 text-xs text-slate-500">{detail}</p></div>;
}
