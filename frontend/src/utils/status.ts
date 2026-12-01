import type { FiscalStatus, FiscalStatusValue, IssueSeverity, IssueSeverityValue } from '../types/api';

const fiscalStatusByNumber: Record<number, FiscalStatus> = {
  0: 'NotConsulted',
  1: 'Processing',
  2: 'Regular',
  3: 'Attention',
  4: 'Irregular',
  5: 'QueryError',
  6: 'DataUnavailable'
};

export function fiscalStatusMeta(status: FiscalStatusValue) {
  const map: Record<FiscalStatus, { label: string; color: string; description: string }> = {
    NotConsulted: { label: 'Nao consultado', color: 'bg-slate-400', description: 'CNPJ ainda sem consulta fiscal registrada.' },
    Processing: { label: 'Em processamento', color: 'bg-blue-400', description: 'Consulta em andamento.' },
    Regular: { label: 'Regular', color: 'bg-emerald-500', description: 'Nenhuma pendencia encontrada.' },
    Attention: { label: 'Atenção', color: 'bg-amber-500', description: 'Ha sinais que merecem revisao do contador.' },
    Irregular: { label: 'Irregular', color: 'bg-rose-600', description: 'Pendencia fiscal detectada.' },
    QueryError: { label: 'Erro na consulta', color: 'bg-orange-600', description: 'A fonte fiscal nao respondeu corretamente.' },
    DataUnavailable: { label: 'Dados indisponiveis', color: 'bg-slate-500', description: 'Nao foi possivel confirmar a situacao.' }
  };
  const normalized = normalizeFiscalStatus(status);
  return map[normalized] ?? map.NotConsulted;
}

export function severityClass(severity: IssueSeverityValue) {
  const normalized = normalizeSeverity(severity);
  const map: Record<IssueSeverity, string> = {
    Informational: 'text-slate-600 bg-slate-100',
    Low: 'text-blue-700 bg-blue-50',
    Medium: 'text-amber-700 bg-amber-50',
    High: 'text-orange-700 bg-orange-50',
    Critical: 'text-rose-700 bg-rose-50'
  };
  return map[normalized] ?? map.Informational;
}

export function severityLabel(severity: IssueSeverityValue) {
  const value = String(severity ?? '').trim().toLocaleLowerCase('pt-BR');
  const labels: Record<string, string> = {
    '0': 'Informativa', informational: 'Informativa', informativa: 'Informativa',
    '1': 'Baixa', low: 'Baixa', baixa: 'Baixa',
    '2': 'Média', medium: 'Média', media: 'Média', média: 'Média',
    '3': 'Alta', high: 'Alta', alta: 'Alta',
    '4': 'Crítica', critical: 'Crítica', critica: 'Crítica', crítica: 'Crítica'
  };
  return labels[value] ?? 'Informativa';
}

export function riskClass(level?: string) {
  const normalized = (level ?? '').toLowerCase();
  if (normalized.includes('critico') || normalized.includes('critical')) return 'text-rose-700 bg-rose-50';
  if (normalized.includes('alto') || normalized.includes('high')) return 'text-orange-700 bg-orange-50';
  if (normalized.includes('medio') || normalized.includes('médio') || normalized.includes('medium')) return 'text-amber-700 bg-amber-50';
  if (normalized.includes('baixo') || normalized.includes('low')) return 'text-emerald-700 bg-emerald-50';
  return 'text-slate-600 bg-slate-100';
}

export function riskLabel(level?: string) {
  const normalized = (level ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR');
  if (normalized.includes('critical') || normalized.includes('critico')) return 'Crítico';
  if (normalized.includes('high') || normalized.includes('alto')) return 'Alto';
  if (normalized.includes('medium') || normalized.includes('medio')) return 'Médio';
  if (normalized.includes('low') || normalized.includes('baixo')) return 'Baixo';
  return level || 'Não classificado';
}

export function impactLabel(level?: string) {
  return riskLabel(level);
}

export function recommendationPriorityLabel(priority?: string) {
  const normalized = (priority ?? '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR');
  if (normalized.includes('critical') || normalized.includes('critica')) return 'Crítica';
  if (normalized.includes('high') || normalized.includes('alta')) return 'Alta';
  if (normalized.includes('medium') || normalized.includes('media')) return 'Média';
  if (normalized.includes('low') || normalized.includes('baixa')) return 'Baixa';
  if (normalized.includes('informational') || normalized.includes('informativa')) return 'Informativa';
  return priority || 'Informativa';
}

function normalizeFiscalStatus(status: FiscalStatusValue): FiscalStatus {
  if (typeof status === 'number') {
    return fiscalStatusByNumber[status] ?? 'NotConsulted';
  }

  if (typeof status === 'string') {
    if (/^\d+$/.test(status)) {
      return fiscalStatusByNumber[Number(status)] ?? 'NotConsulted';
    }
    return status as FiscalStatus;
  }

  return 'NotConsulted';
}

function normalizeSeverity(severity: IssueSeverityValue): IssueSeverity {
  const byNumber: Record<number, IssueSeverity> = {
    0: 'Informational',
    1: 'Low',
    2: 'Medium',
    3: 'High',
    4: 'Critical'
  };

  if (typeof severity === 'number') {
    return byNumber[severity] ?? 'Informational';
  }

  if (typeof severity === 'string' && /^\d+$/.test(severity)) {
    return byNumber[Number(severity)] ?? 'Informational';
  }

  if (typeof severity === 'string') {
    const normalized = severity.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLocaleLowerCase('pt-BR');
    const byLabel: Record<string, IssueSeverity> = {
      informational: 'Informational', informativa: 'Informational',
      low: 'Low', baixa: 'Low',
      medium: 'Medium', media: 'Medium',
      high: 'High', alta: 'High',
      critical: 'Critical', critica: 'Critical'
    };
    return byLabel[normalized] ?? 'Informational';
  }

  return 'Informational';
}
