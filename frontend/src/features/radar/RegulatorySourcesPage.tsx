import { AlertTriangle, CheckCircle2, DatabaseZap, FileCheck2, Gauge, History, RefreshCw, ShieldAlert } from 'lucide-react';
import { useEffect, useState } from 'react';
import { api } from '../../services/api';
import type { RegulatorySourceHealthSummary } from '../../types/api';

export function RegulatorySourcesPage() {
  const [data, setData] = useState<RegulatorySourceHealthSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  const load = () => {
    setLoading(true);
    setError('');
    api<RegulatorySourceHealthSummary>('/api/regulatory-radar/sources')
      .then(setData)
      .catch((err) => setError(err.message))
      .finally(() => setLoading(false));
  };

  useEffect(() => {
    load();
  }, []);

  if (loading) {
    return <div className="rounded-md border border-slate-200 bg-white p-5 text-sm text-slate-600">Carregando fontes oficiais...</div>;
  }

  if (error || !data) {
    return <div className="rounded-md border border-rose-200 bg-rose-50 p-5 text-sm text-rose-700">Não foi possível carregar as fontes. {error}</div>;
  }

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-2xl font-bold text-fiscal-navy">Fontes oficiais e cobertura</h1>
          <p className="text-sm text-slate-500">Saúde das integrações usadas pelo radar fiscal e regulatório.</p>
        </div>
        <button type="button" className="btn-secondary text-sm" onClick={load}>
          <RefreshCw size={16} /> Recarregar
        </button>
      </div>

      <section className="grid gap-4 md:grid-cols-4">
        <SourceMetric icon={DatabaseZap} label="Fontes mapeadas" value={String(data.totalSources)} tone="blue" />
        <SourceMetric icon={CheckCircle2} label="Operando" value={String(data.onlineSources)} tone="green" />
        <SourceMetric icon={AlertTriangle} label="Em atenção" value={String(data.attentionSources)} tone="amber" />
        <SourceMetric icon={ShieldAlert} label="Com falha" value={String(data.offlineSources)} tone="rose" />
      </section>

      <section className="rounded-md border border-blue-100 bg-blue-50 p-4 text-sm leading-6 text-fiscal-navy">
        Última coleta bem-sucedida:{' '}
        <strong>{data.lastSuccessfulRunAt ? new Date(data.lastSuccessfulRunAt).toLocaleString('pt-BR') : 'ainda não registrada'}</strong>.
        <span className="ml-1 text-slate-600">
          Essa tela não consulta fontes externas; ela lê o histórico persistido para explicar a cobertura do radar.
        </span>
      </section>

      <section className="grid gap-4 xl:grid-cols-2">
        {data.sources.map((source) => (
          <article key={source.sourceKey} className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
            <div className="flex flex-wrap items-start justify-between gap-3">
              <div>
                <div className="text-lg font-semibold text-fiscal-navy">{source.sourceName}</div>
                <div className="mt-1 text-xs text-slate-500">{source.sourceKey}</div>
              </div>
              <span className={`rounded-md px-3 py-1 text-xs font-semibold ${sourceStatusClass(source.status)}`}>
                {source.statusLabel}
              </span>
            </div>

            <div className="mt-4 grid gap-3 sm:grid-cols-4">
              <MiniMetric icon={History} label="Execuções" value={source.totalRuns} />
              <MiniMetric icon={Gauge} label="Sucesso" value={`${source.successRatePercent}%`} />
              <MiniMetric icon={FileCheck2} label="Aceitos" value={source.totalDocumentsAccepted} />
              <MiniMetric icon={DatabaseZap} label="Tempo médio" value={`${source.averageDurationMs} ms`} />
            </div>

            <div className="mt-4 grid gap-3 md:grid-cols-2">
              <Info label="Última execução" value={source.lastRunAt ? new Date(source.lastRunAt).toLocaleString('pt-BR') : 'Sem execução'} />
              <Info label="Último sucesso" value={source.lastSuccessAt ? new Date(source.lastSuccessAt).toLocaleString('pt-BR') : 'Sem sucesso registrado'} />
              <Info label="Lidos na última execução" value={String(source.documentsFoundLastRun)} />
              <Info label="Aceitos na última execução" value={String(source.documentsAcceptedLastRun)} />
            </div>

            <div className={`mt-4 rounded-md p-3 text-sm leading-6 ${source.lastError ? 'bg-rose-50 text-rose-700' : 'bg-slate-50 text-slate-600'}`}>
              {source.lastError || source.statusMessage || 'Fonte registrada.'}
            </div>
          </article>
        ))}
      </section>
    </div>
  );
}

function SourceMetric({ icon: Icon, label, value, tone }: { icon: typeof DatabaseZap; label: string; value: string; tone: 'blue' | 'green' | 'amber' | 'rose' }) {
  const toneClass = {
    blue: 'text-fiscal-blue bg-blue-50',
    green: 'text-emerald-700 bg-emerald-50',
    amber: 'text-amber-700 bg-amber-50',
    rose: 'text-rose-700 bg-rose-50'
  }[tone];

  return (
    <div className="rounded-md border border-slate-200 bg-white p-4 shadow-sm">
      <div className={`inline-flex rounded-md p-2 ${toneClass}`}>
        <Icon size={20} />
      </div>
      <div className="mt-3 text-sm text-slate-500">{label}</div>
      <div className="mt-1 text-2xl font-bold text-fiscal-navy">{value}</div>
    </div>
  );
}

function MiniMetric({ icon: Icon, label, value }: { icon: typeof History; label: string; value: string | number }) {
  return (
    <div className="rounded-md bg-slate-50 p-3">
      <Icon size={15} className="text-fiscal-blue" />
      <div className="mt-2 text-[11px] uppercase text-slate-400">{label}</div>
      <div className="font-semibold text-fiscal-navy">{value}</div>
    </div>
  );
}

function Info({ label, value }: { label: string; value: string }) {
  return (
    <div>
      <div className="text-xs uppercase text-slate-400">{label}</div>
      <div className="mt-1 text-sm font-medium text-fiscal-ink">{value}</div>
    </div>
  );
}

function sourceStatusClass(status: string) {
  if (status === 'online') {
    return 'bg-emerald-50 text-emerald-700';
  }

  if (status === 'offline') {
    return 'bg-rose-50 text-rose-700';
  }

  if (status === 'attention') {
    return 'bg-amber-50 text-amber-700';
  }

  return 'bg-slate-100 text-slate-600';
}
