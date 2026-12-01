# Modelo de negócio — FiscalGuard Tech

## Resumo da oferta

O FiscalGuard é um SaaS B2B para escritórios contábeis. A cobrança mensal acompanha o tamanho da carteira monitorada; a frequência de verificação, a capacidade da equipe, o histórico e os alertas por e-mail crescem junto com o plano.

| Plano | Preço mensal de lançamento | Carteira | Equipe | Verificação automática | Alertas por e-mail | Histórico |
|---|---:|---:|---:|---|---|---|
| Gratuito | R$ 0 | 2 CNPJs | 1 usuário | A cada 7 dias | Não | Essencial |
| Essencial | R$ 59,90 | 20 CNPJs | 3 usuários | Diária | Sim | Completo |
| Profissional | R$ 149,90 | 75 CNPJs | 8 usuários | A cada 12 horas | Sim | Completo |
| Escritório | R$ 349,90 | 250 CNPJs | 30 usuários | A cada 6 horas | Sim | Completo |

Os 14 dias de avaliação são uma etapa de aquisição, com limite de 5 CNPJs e 3 usuários. Depois do período, o escritório escolhe um plano pago ou segue no plano gratuito, com os limites correspondentes. O plano Gratuito permanece disponível sem prazo de expiração.

## Por que cobrar por carteira

- O número de CNPJs é simples de entender e acompanha o volume de valor entregue ao escritório.
- Limites claros evitam cobrança imprevisível por consulta.
- A frequência maior nos planos superiores representa mais atualizações e mais processamento por cliente monitorado.
- A equipe e o histórico atendem à colaboração e à prestação de contas do escritório.
- O plano gratuito permite conhecer o fluxo antes de assumir uma mensalidade.

## Aquisição e expansão

1. **Experimentação:** cadastro e avaliação de 14 dias para o escritório importar uma pequena carteira e observar alertas, recomendações e histórico.
2. **Conversão:** escolha entre Profissional e Escritório conforme quantidade de CNPJs, equipe e frequência necessária.
3. **Expansão:** upgrade quando a carteira ou a equipe exceder os limites; as regras atuais impedem a contratação de um plano cujo limite seja inferior ao uso ativo.
4. **Retenção:** o histórico por empresa, o acompanhamento de alertas e os relatórios preservam contexto operacional e facilitam demonstrar o trabalho ao cliente.
5. **Cobrança:** checkout mensal recorrente hospedado pelo Asaas; o plano só é ativado após confirmação autenticada do provedor.

## Cenários de receita recorrente bruta

São exemplos aritméticos para conversa comercial, sem previsão de conversão, churn, impostos ou margem:

| Escritórios ativos | Composição | MRR bruto ilustrativo |
|---:|---|---:|
| 10 | 8 Profissional + 2 Escritório | R$ 1.899,00 |
| 50 | 35 Profissional + 15 Escritório | R$ 10.495,00 |
| 100 | 70 Profissional + 30 Escritório | R$ 20.990,00 |

MRR é a soma das mensalidades contratadas em um mês. Não representa receita líquida nem resultado financeiro.

## Hipóteses a validar antes de escalar

Os preços de R$ 59,90, R$ 149,90 e R$ 349,90 são uma proposta inicial de lançamento configurada no produto, não resultado de pesquisa de disposição a pagar. Validar com escritórios reais antes de tratá-los como preços definitivos. Medir conversão da avaliação, uso por faixa de carteira, cancelamento, custo de aquisição, custo do Asaas, consumo e limites das fontes externas, custo de e-mail, suporte e infraestrutura. A frequência anunciada é a cadência-alvo do plano; indisponibilidade das fontes externas pode afetar uma execução específica.

Não prometer consultas a débitos, DAS ou pendências fiscais protegidas por autenticação. A cobertura do MVP considera dados públicos e sinais regulatórios com fonte e data identificáveis.

## Configuração comercial e cobrança

Os preços padrão ficam em `Billing:Asaas:PlanPrices` no `appsettings.json`. Configurações do ambiente podem sobrescrevê-los sem alterar o código. Para produção, configurar também `Billing__Asaas__ApiKey`, `Billing__Asaas__WebhookToken`, `Billing__Asaas__ReturnUrl`, API/checkout de produção e webhooks autenticados. Sem credenciais de produção válidas, os valores podem ser apresentados, mas o checkout não ficará disponível.

O checkout recorrente atualmente usa cartão de crédito. Formas adicionais só devem ser anunciadas após implementação e validação na conta Asaas utilizada.
