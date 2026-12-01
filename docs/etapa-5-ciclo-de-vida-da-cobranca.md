# Etapa 5 — Ciclo de vida da cobrança

## O que foi entregue

- Cancelamento de assinatura pelo próprio escritório, solicitado ao Asaas e concluído localmente somente após o webhook `SUBSCRIPTION_DELETED`.
- Histórico organizacional das cobranças recorrentes recebidas por webhook, com vencimento, meio de pagamento, valor, status e link da fatura.
- Prazo de tolerância de inadimplência configurável. O escritório continua monitorando a carteira durante o prazo; novas inclusões são bloqueadas. Ao fim, o monitoramento automático é suspenso até a confirmação de pagamento.
- Registro de auditoria da solicitação de cancelamento e tratamento idempotente de webhooks.

## Endpoints

- `POST /api/subscription/cancel` — Owner/Administrator solicita o cancelamento no Asaas.
- `GET /api/subscription/payments` — lista até 50 cobranças da organização autenticada.
- `GET /api/subscription` — inclui `pastDueSince`, `pastDueGraceEndsAt`, `cancellationRequestedAt` e `canCancel`.
- `POST /api/webhooks/asaas` — sincroniza pagamentos e alterações de assinatura.

## Configuração

`Billing:PastDueGraceDays` define os dias de tolerância; padrão 5 e limite aceito de 0 a 30. Configure como variável de ambiente em produção:

```text
Billing__PastDueGraceDays=5
```

O webhook do Asaas precisa estar publicamente acessível e configurado com `authToken` correspondente a `Billing__Asaas__WebhookToken`. Use entrega sequencial para preservar a ordem dos eventos e habilite os eventos `PAYMENT_CREATED`, `PAYMENT_CONFIRMED`, `PAYMENT_RECEIVED`, `PAYMENT_OVERDUE`, `PAYMENT_REFUNDED`, `PAYMENT_PARTIALLY_REFUNDED`, `PAYMENT_CHARGEBACK_REQUESTED`, `PAYMENT_DELETED`, `PAYMENT_RESTORED`, `SUBSCRIPTION_DELETED` e `SUBSCRIPTION_INACTIVATED`, além dos eventos de checkout descritos na Etapa 4.

## Comportamento de cancelamento

O FiscalGuard chama `DELETE /v3/subscriptions/{id}` do Asaas. A documentação do provedor informa que a remoção interrompe a recorrência e também remove cobranças pendentes ou vencidas ligadas à assinatura; cobranças pagas permanecem. Por isso a tela pede confirmação explícita antes da chamada. O Asaas comunica a remoção por webhook, que então move a organização para o plano gratuito.

Se o provedor não responder ou rejeitar a solicitação, o sistema mantém a assinatura e informa que o cancelamento não foi confirmado. A tela não oferece cancelamento para perfis sem permissão de Owner/Administrator, e a API também valida essa permissão.

## Limites operacionais

- O histórico é construído a partir dos webhooks recebidos depois da implantação; não importa cobranças antigas automaticamente.
- Se o Asaas não conseguir entregar o webhook, estados e histórico podem demorar para refletir a situação até a reentrega do evento pelo provedor.
- O prazo de tolerância é política comercial do produto e deve ser confirmado antes da produção.
- Cancelamento interrompe a recorrência segundo a semântica do Asaas descrita acima. Não há prorrateio nem reembolso automático implementado pelo FiscalGuard.

## Referências do provedor

- [Remover uma assinatura](https://docs.asaas.com/reference/remove-subscription)
- [Eventos de assinatura](https://docs.asaas.com/docs/subscription-events)
- [Webhook para cobranças](https://docs.asaas.com/docs/webhook-para-cobrancas)
