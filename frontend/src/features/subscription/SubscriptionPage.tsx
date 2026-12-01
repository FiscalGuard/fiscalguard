import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { ArrowUpRight, Check, CreditCard, ExternalLink, RefreshCw, ShieldCheck, XCircle } from 'lucide-react';
import { api } from '../../services/api';
import type { BillingCheckout, BillingCheckoutStatus, BillingPayment, Plan, Subscription } from '../../types/api';
import { getSession } from '../../services/session';

export function SubscriptionPage() {
  const [plans, setPlans] = useState<Plan[]>([]);
  const [subscription, setSubscription] = useState<Subscription | null>(null);
  const [payments, setPayments] = useState<BillingPayment[]>([]);
  const [error, setError] = useState('');
  const [busyPlan, setBusyPlan] = useState('');
  const [canceling, setCanceling] = useState(false);
  const [notice, setNotice] = useState('');
  const role = getSession()?.role;
  const canManageBilling = role === 'Owner' || role === 'Administrator';

  async function load() {
    try {
      const [planData, subscriptionData, paymentData] = await Promise.all([
        api<Plan[]>('/api/plans'),
        api<Subscription>('/api/subscription'),
        api<BillingPayment[]>('/api/subscription/payments')
      ]);
      setPlans(planData);
      setSubscription(subscriptionData);
      setPayments(paymentData);
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível carregar os planos e a assinatura.');
    }
  }

  useEffect(() => {
    void load();
    const attemptId = new URLSearchParams(window.location.search).get('billingAttemptId');
    if (!attemptId) return;
    let checks = 0;
    let finished = false;
    setNotice('Retorno do checkout recebido. Aguardando confirmação segura do Asaas…');
    const refreshStatus = async () => {
      if (finished) return;
      checks += 1;
      try {
        const checkout = await api<BillingCheckoutStatus>(`/api/subscription/checkout/${attemptId}`);
        if (checkout.status === 'Paid') {
          finished = true;
          await load();
          setNotice(`Pagamento confirmado. O plano ${checkout.planName} já está ativo.`);
          window.history.replaceState({}, '', window.location.pathname);
        } else if (checkout.status === 'Canceled' || checkout.status === 'Expired') {
          finished = true;
          setNotice(checkout.status === 'Canceled' ? 'A contratação foi cancelada. Seu plano atual continua ativo.' : 'O checkout expirou. Você pode iniciar uma nova contratação.');
          window.history.replaceState({}, '', window.location.pathname);
        } else if (checks >= 12) {
          finished = true;
          setNotice('O Asaas ainda não confirmou o pagamento. O plano atual foi mantido; atualize esta página em instantes para consultar novamente.');
        }
      } catch {
        if (checks >= 12) {
          finished = true;
          setNotice('Ainda não foi possível consultar a confirmação do pagamento. O plano só será alterado após a confirmação oficial do Asaas.');
        }
      }
    };
    void refreshStatus();
    const timer = window.setInterval(() => void refreshStatus(), 5000);
    return () => window.clearInterval(timer);
  }, []);

  async function selectFreePlan(planCode: string) {
    setBusyPlan(planCode);
    setError('');
    try {
      await api('/api/subscription/plan', { method: 'PATCH', body: JSON.stringify({ planCode }) });
      await load();
      setNotice('Plano atualizado. Os limites e a frequência de monitoramento já refletem a nova assinatura.');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível atualizar o plano.');
    } finally {
      setBusyPlan('');
    }
  }

  async function startCheckout(planCode: string) {
    setBusyPlan(planCode);
    setError('');
    try {
      const checkout = await api<BillingCheckout>('/api/subscription/checkout', {
        method: 'POST',
        body: JSON.stringify({ planCode })
      });
      window.location.assign(checkout.checkoutUrl);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível iniciar a contratação.');
      setBusyPlan('');
    }
  }

  async function requestCancellation() {
    if (!window.confirm('Deseja cancelar a assinatura recorrente? O Asaas interromperá as próximas cobranças e removerá cobranças pendentes ou vencidas vinculadas a essa recorrência. Pagamentos já realizados permanecem registrados. O escritório será movido para o plano gratuito após a confirmação do Asaas.')) return;
    setCanceling(true);
    setError('');
    try {
      await api('/api/subscription/cancel', { method: 'POST' });
      await load();
      setNotice('Solicitação enviada ao Asaas. A assinatura e o plano serão atualizados após a confirmação do webhook.');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Não foi possível solicitar o cancelamento.');
    } finally {
      setCanceling(false);
    }
  }

  const isPaid = (code: string) => code !== 'trial' && code !== 'free';

  return (
    <div className="space-y-6">
      <header>
        <div className="text-xs font-semibold uppercase tracking-wide text-fiscal-blue">Planos e cobrança</div>
        <h1 className="mt-1 text-3xl font-bold text-fiscal-navy">Escolha como crescer com o FiscalGuard</h1>
        <p className="mt-2 max-w-3xl text-sm leading-6 text-slate-500">Planos que acompanham o tamanho da carteira e a urgência do monitoramento. A contratação recorrente é processada em ambiente seguro do Asaas.</p>
      </header>

      {error && <div role="alert" className="rounded-md bg-rose-50 p-3 text-sm text-rose-700">{error}</div>}
      {notice && <div className="rounded-md bg-emerald-50 p-3 text-sm text-emerald-800">{notice}</div>}

      {subscription && <section className="grid gap-4 rounded-md border border-slate-200 bg-white p-5 shadow-sm md:grid-cols-[1fr_auto] md:items-center">
        <div>
          <div className="flex items-center gap-2 text-xs font-semibold uppercase tracking-wide text-fiscal-blue"><ShieldCheck size={15} /> Assinatura vigente</div>
          <h2 className="mt-2 text-xl font-bold text-fiscal-navy">{subscription.planName} <span className="text-sm font-medium text-slate-500">· {subscriptionStatus(subscription.status)}</span></h2>
          <p className="mt-1 text-sm text-slate-600">{subscription.activeCompanies} de {subscription.cnpjLimit} CNPJs · {subscription.activeUsers} de {subscription.userLimit} usuários</p>
          <p className="mt-2 text-sm font-medium text-fiscal-blue">Verificações automáticas a cada {formatInterval(subscription.monitoringIntervalMinutes)}</p>
          {subscription.daysRemaining > 0 && <p className="mt-1 text-xs text-slate-500">Período de avaliação: {subscription.daysRemaining} dias restantes.</p>}
        </div>
        <div className="flex flex-col items-start gap-3">
          {subscription.trialEndsAt && <div className="rounded-md bg-blue-50 px-4 py-3 text-sm text-fiscal-navy"><span className="font-semibold">Próximo passo</span><p className="mt-1 text-xs text-slate-600">Selecione um plano pago antes do fim do período de avaliação para manter o monitoramento.</p></div>}
          {canManageBilling && subscription.canCancel && !subscription.cancellationRequestedAt && <button type="button" className="btn-secondary border-rose-200 text-rose-700 hover:bg-rose-50" onClick={() => void requestCancellation()} disabled={canceling}><XCircle size={16} />{canceling ? 'Enviando solicitação…' : 'Cancelar assinatura'}</button>}
          {subscription.cancellationRequestedAt && <p className="rounded-md bg-amber-50 px-3 py-2 text-xs text-amber-800">Cancelamento solicitado em {new Date(subscription.cancellationRequestedAt).toLocaleString('pt-BR')}. Aguardando confirmação do Asaas.</p>}
        </div>
      </section>}

      {subscription?.pastDueSince && <section className={`rounded-md border p-4 text-sm ${subscription.status === 'Blocked' ? 'border-rose-200 bg-rose-50 text-rose-800' : 'border-amber-200 bg-amber-50 text-amber-900'}`}>
        <strong>{subscription.status === 'Blocked' ? 'Período para regularização encerrado' : 'Pagamento pendente'}</strong>
        <p className="mt-1">{subscription.status === 'Blocked' ? 'O monitoramento automático está suspenso. Regularize a cobrança no Asaas para reativar a assinatura.' : `O monitoramento permanece ativo até ${subscription.pastDueGraceEndsAt ? new Date(subscription.pastDueGraceEndsAt).toLocaleDateString('pt-BR') : 'o fim do prazo de regularização'}. Novas empresas não podem ser adicionadas enquanto houver pagamento pendente.`}</p>
      </section>}

      <section className="grid items-stretch gap-4 lg:grid-cols-4">
        {plans.map(plan => {
          const current = subscription?.planCode === plan.code;
          const paid = isPaid(plan.code);
          const canCheckout = paid && plan.monthlyPrice != null && plan.checkoutConfigured;
          return <article key={plan.code} className={`relative flex flex-col rounded-md border bg-white p-5 shadow-sm ${plan.code === 'professional' ? 'border-fiscal-blue ring-1 ring-blue-100' : 'border-slate-200'}`}>
            {plan.code === 'professional' && <span className="absolute -top-3 left-4 rounded-full bg-fiscal-blue px-3 py-1 text-[11px] font-bold text-white">MAIS ESCOLHIDO</span>}
            <div className="flex items-start justify-between gap-2"><h2 className="text-lg font-bold text-fiscal-navy">{plan.name}</h2>{current && <span className="rounded-md bg-emerald-50 px-2 py-1 text-[11px] font-semibold text-emerald-700">Plano atual</span>}</div>
            <p className="mt-3 text-3xl font-bold text-fiscal-navy">{paid ? plan.monthlyPrice == null ? 'Sob consulta' : formatCurrency(plan.monthlyPrice) : plan.code === 'trial' ? `${plan.cnpjLimit} CNPJs` : 'Gratuito'}</p>
            {paid && plan.monthlyPrice != null && <p className="text-xs text-slate-500">por mês · cobrança recorrente</p>}
            <ul className="mt-5 flex-1 space-y-3 text-sm text-slate-600">
              <Feature>{plan.cnpjLimit} CNPJs monitorados</Feature>
              <Feature>{plan.userLimit} usuários na equipe</Feature>
              <Feature>Verificação automática a cada {formatInterval(plan.monitoringIntervalMinutes)}</Feature>
              <Feature>{plan.emailAlerts ? 'Alertas por e-mail' : 'Central de alertas no produto'}</Feature>
              <Feature>{plan.fullHistory ? 'Histórico completo e auditoria' : 'Histórico essencial'}</Feature>
            </ul>
            {paid ? <button className={plan.code === 'professional' ? 'btn-primary mt-6 w-full justify-center' : 'btn-secondary mt-6 w-full justify-center'} disabled={current || !canCheckout || busyPlan === plan.code} onClick={() => void startCheckout(plan.code)}>
              <CreditCard size={16} /> {busyPlan === plan.code ? 'Preparando checkout…' : current ? 'Plano contratado' : canCheckout ? 'Contratar plano' : 'Contratação indisponível'}
            </button> : <button className="btn-secondary mt-6 w-full justify-center" disabled={current || plan.code === 'trial' || busyPlan === plan.code} onClick={() => void selectFreePlan(plan.code)}>
              {current ? 'Plano atual' : plan.code === 'trial' ? 'Avaliação inicial' : busyPlan === plan.code ? 'Atualizando…' : 'Usar plano gratuito'}
            </button>}
            {paid && (!plan.monthlyPrice || !plan.checkoutConfigured) && <p className="mt-2 text-center text-xs leading-5 text-slate-500">{!plan.monthlyPrice ? 'Preço ainda não configurado.' : 'Integração de cobrança ainda não habilitada neste ambiente.'}</p>}
          </article>;
        })}
      </section>

      <section className="rounded-md border border-slate-200 bg-white p-5 shadow-sm">
        <div className="flex flex-wrap items-center justify-between gap-3"><div><h2 className="font-semibold text-fiscal-navy">Histórico de cobranças</h2><p className="mt-1 text-sm text-slate-500">Acompanhe vencimentos, pagamentos e acesse as faturas emitidas pelo Asaas.</p></div><span className="rounded-md bg-slate-100 px-3 py-1 text-xs font-semibold text-slate-600">{payments.length} cobranças</span></div>
        {payments.length === 0 ? <p className="mt-4 rounded-md bg-slate-50 p-4 text-sm text-slate-600">As cobranças recorrentes aparecerão aqui quando forem geradas pelo Asaas. O checkout, por si só, ainda não representa uma cobrança paga.</p> : <div className="mt-4 overflow-x-auto"><table className="w-full min-w-[620px] text-left text-sm"><thead className="border-b border-slate-200 text-xs uppercase tracking-wide text-slate-500"><tr><th className="px-3 py-3">Vencimento</th><th className="px-3 py-3">Forma</th><th className="px-3 py-3">Valor</th><th className="px-3 py-3">Situação</th><th className="px-3 py-3">Fatura</th></tr></thead><tbody className="divide-y divide-slate-100">{payments.map(payment => <tr key={payment.providerPaymentId}><td className="px-3 py-3">{payment.dueDate ? new Date(`${payment.dueDate}T00:00:00`).toLocaleDateString('pt-BR') : '—'}</td><td className="px-3 py-3">{billingTypeLabel(payment.billingType)}</td><td className="px-3 py-3 font-semibold">{formatCurrency(payment.amount)}</td><td className="px-3 py-3"><span className={`rounded-md px-2 py-1 text-xs font-semibold ${paymentStatusClass(payment.status)}`}>{paymentStatusLabel(payment.status)}</span></td><td className="px-3 py-3">{payment.invoiceUrl || payment.bankSlipUrl ? <a className="inline-flex items-center gap-1 font-semibold text-fiscal-blue hover:underline" href={payment.invoiceUrl || payment.bankSlipUrl} target="_blank" rel="noreferrer">Abrir <ExternalLink size={13} /></a> : '—'}</td></tr>)}</tbody></table></div>}
      </section>

      <section className="flex flex-wrap items-start gap-3 rounded-md border border-blue-100 bg-blue-50 p-4 text-sm text-slate-700"><RefreshCw size={18} className="mt-0.5 shrink-0 text-fiscal-blue" /><p><strong className="text-fiscal-navy">A ativação é confirmada pelo Asaas.</strong> Voltar da página de pagamento não ativa o plano; o FiscalGuard aguarda a notificação segura do pagamento antes de aplicar os novos limites e a frequência de monitoramento.<span className="mt-1 block text-xs text-slate-500">O checkout recorrente aceita cartão de crédito. As condições de cobrança são apresentadas pelo provedor antes da confirmação.</span></p><ArrowUpRight size={16} className="ml-auto shrink-0 text-slate-400" /></section>
    </div>
  );
}

function Feature({ children }: { children: ReactNode }) { return <li className="flex gap-2"><Check size={16} className="mt-0.5 shrink-0 text-emerald-600" />{children}</li>; }

function formatCurrency(amount: number) { return new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' }).format(amount); }
function subscriptionStatus(status: string) { return ({ Trial: 'em avaliação', Free: 'gratuito', Active: 'ativa', PastDue: 'pagamento pendente', Blocked: 'bloqueada', Canceled: 'cancelada' } as Record<string, string>)[status] || status; }
function paymentStatusLabel(status: string) { return ({ Pending: 'Pendente', Confirmed: 'Confirmado', Paid: 'Pago', Overdue: 'Vencido', Refunded: 'Estornado', PartiallyRefunded: 'Estorno parcial', Chargeback: 'Contestação', Canceled: 'Cancelado' } as Record<string, string>)[status] || status; }
function paymentStatusClass(status: string) { return ({ Paid: 'bg-emerald-50 text-emerald-700', Confirmed: 'bg-blue-50 text-blue-700', Overdue: 'bg-rose-50 text-rose-700', Refunded: 'bg-slate-100 text-slate-600', Chargeback: 'bg-rose-50 text-rose-700' } as Record<string, string>)[status] || 'bg-amber-50 text-amber-800'; }
function billingTypeLabel(type?: string) { return ({ CREDIT_CARD: 'Cartão de crédito', PIX: 'Pix', BOLETO: 'Boleto' } as Record<string, string>)[type || ''] || type || '—'; }
function formatInterval(minutes: number) {
  if (minutes % 1440 === 0) { const days = minutes / 1440; return days === 1 ? '1 dia' : `${days} dias`; }
  if (minutes % 60 === 0) { const hours = minutes / 60; return hours === 1 ? '1 hora' : `${hours} horas`; }
  return `${minutes} minutos`;
}
