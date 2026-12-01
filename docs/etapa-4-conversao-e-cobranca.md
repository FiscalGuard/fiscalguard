# Etapa 4 — Conversão e cobrança recorrente

## Fluxo comercial implementado

1. O escritório escolhe um plano pago na tela **Plano e assinatura**.
2. O FiscalGuard cria ou reutiliza o cadastro do pagador no Asaas e gera um checkout mensal recorrente hospedado pelo provedor.
3. O pagador informa os dados de pagamento diretamente no Asaas.
4. O FiscalGuard mantém o plano anterior enquanto a compra estiver pendente.
5. Somente o webhook autenticado `CHECKOUT_PAID` ativa o novo plano e aplica seus limites e periodicidade de monitoramento.
6. Eventos de assinatura e pagamento mantêm o estado sincronizado; eventos repetidos são deduplicados pelo identificador do Asaas.

O retorno do navegador não ativa uma assinatura. A tela informa isso explicitamente. Trocas diretas para planos pagos pelo endpoint antigo foram bloqueadas para impedir concessão de acesso sem pagamento.

## Provedor e modalidade

Asaas Checkout com recorrência mensal por cartão de crédito. O checkout é hospedado pelo Asaas; o FiscalGuard não recebe nem armazena dados de cartão. O ambiente de desenvolvimento aponta para Sandbox. A conta comercial precisa habilitar Checkout e Webhooks antes da produção.

## Configuração

Os preços padrão de lançamento são R$ 59,90 para Essencial, R$ 149,90 para Profissional e R$ 349,90 para Escritório. Eles podem ser substituídos por configuração do ambiente. A proposta comercial e suas hipóteses estão documentadas em [Modelo de negócio](modelo-de-negocio-fiscalguard.md). Configure credenciais como variáveis protegidas:

```text
Billing__Asaas__ApiKey=<chave da conta Asaas>
Billing__Asaas__WebhookToken=<token aleatório forte, com pelo menos 32 caracteres>
Billing__Asaas__PlanPrices__essential=59.90
Billing__Asaas__PlanPrices__professional=149.90
Billing__Asaas__PlanPrices__office=349.90
Billing__Asaas__ReturnUrl=https://<dominio-do-produto>/app/plano?pagamento=retorno
Billing__Asaas__ApiBaseUrl=https://api.asaas.com/v3/
Billing__Asaas__CheckoutBaseUrl=https://asaas.com/checkoutSession/show
```

Em desenvolvimento, `appsettings.Development.json` já aponta para a API e o Checkout Sandbox. Use chaves Sandbox e preços somente para validar o fluxo. Não grave credenciais em `appsettings.json` nem no repositório.

## Webhook Asaas

Configure o endpoint público `POST https://<dominio-api>/api/webhooks/asaas`, com o mesmo token em `authToken` do Asaas. Configure entrega sequencial e os eventos:

- `CHECKOUT_PAID`, `CHECKOUT_CANCELED`, `CHECKOUT_EXPIRED`;
- `SUBSCRIPTION_CREATED`, `SUBSCRIPTION_INACTIVATED`, `SUBSCRIPTION_DELETED`;
- `PAYMENT_CREATED`, `PAYMENT_CONFIRMED`, `PAYMENT_RECEIVED`, `PAYMENT_OVERDUE`, `PAYMENT_REFUNDED`, `PAYMENT_PARTIALLY_REFUNDED`, `PAYMENT_CHARGEBACK_REQUESTED`, `PAYMENT_DELETED`, `PAYMENT_RESTORED`.

O token recebido no header `asaas-access-token` é comparado em tempo constante. IDs de evento são persistidos em tabela com índice único para idempotência. Eventos de checkout não guardam o corpo recebido; dados de cartão não passam pelo FiscalGuard.

## Endpoints

- `GET /api/plans`: recursos e preço mensal configurado; preço ausente é retornado como nulo.
- `POST /api/subscription/checkout`: inicia checkout para membro Owner/Administrator.
- `POST /api/webhooks/asaas`: recebe confirmações e alterações de cobrança.
- `GET /api/subscription`: mostra plano e situação aplicados.
- `PATCH /api/subscription/plan`: permanece para migrar ao plano gratuito; não concede acesso a plano pago.

## Banco de dados

A migration `20261117170000_AsaasSubscriptionCheckout` persiste tentativas de checkout, IDs de cliente/assinatura do provedor e eventos de webhook. A API aplica migrations na inicialização pelo mecanismo existente.

## Limites conhecidos desta etapa

- O produto ainda depende da conta Asaas, credenciais, preços aprovados e configuração do webhook para aceitar cobranças reais.
- O estado `PastDue` inicia o prazo de tolerância configurado em `Billing:PastDueGraceDays`; novas inclusões ficam bloqueadas durante esse período e o monitoramento existente continua até o prazo terminar.
- O cancelamento, histórico de pagamentos e prazo de regularização são descritos na [Etapa 5 — ciclo de vida da cobrança](etapa-5-ciclo-de-vida-da-cobranca.md).
- A modalidade de checkout recorrente entregue nesta etapa usa cartão de crédito. A oferta de Pix depende de um fluxo recorrente compatível com a conta e o produto Asaas habilitado.
