# Deploy de produção

## Situação do produto

O backend e o frontend podem ser publicados separadamente. A API exige PostgreSQL, SMTP, uma chave JWT privada e uma origem HTTPS explícita para o frontend. O provedor de CNPJ usa dados cadastrais públicos da BrasilAPI; ele não consulta débitos, DAS em aberto nem pendências que dependem de autenticação do contribuinte.

## Configuração obrigatória

Configure os valores no gerenciador de segredos do ambiente, não em arquivos versionados:

```text
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__DefaultConnection=<connection string PostgreSQL com TLS>
Jwt__Secret=<segredo aleatório com pelo menos 32 bytes>
Cors__AllowedOrigins__0=https://<domínio-do-frontend>
Monitoring__AllowManualConsultations=false
FiscalData__Provider=BrasilApi
FiscalData__BrasilApiBaseUrl=https://brasilapi.com.br/api/
Smtp__Host=<servidor SMTP>
Smtp__Port=587
Smtp__EnableSsl=true
Smtp__From=<remetente verificado>
Smtp__Username=<usuário SMTP>
Smtp__Password=<segredo SMTP>
```

Defina `VITE_API_URL=https://<domínio-da-api>` no ambiente de build do frontend. Não publique Swagger em produção. Configure limites de conexão e TLS no PostgreSQL gerenciado e restrinja acesso de rede à API e ao banco.

Para habilitar temporariamente o botão e o endpoint de consulta manual em uma publicação de demonstração, defina `Monitoring__AllowManualConsultations=true` no ambiente da API e reinicie o serviço. Remova a variável ou defina `false` para desativar. A flag não interrompe nem habilita o agendador automático; ele segue a cadência contratada no plano.

## Banco e migrations

O startup não aplica migrations em produção. Gere e revise um bundle de migration no pipeline de release e execute-o uma única vez, antes de publicar a nova versão da API:

```powershell
dotnet tool restore
$env:ConnectionStrings__DefaultConnection = "<connection string de migration>"
dotnet ef migrations bundle --project src/FiscalGuard.Infrastructure --startup-project src/FiscalGuard.Api --self-contained --runtime linux-x64 --output artifacts/efbundle
```

No host de produção, execute `./efbundle --connection "<connection string de produção>"`. Para Windows, gere o bundle com `--runtime win-x64`. Faça backup antes da migration e valide a restauração em ambiente separado; não use o `BaselineEnsureCreatedDevelopmentDatabaseAsync` para promover bancos de produção.

A migration `ProductionHardening` associa cada refresh token a uma sessão e adiciona controle otimista de concorrência às empresas. Ela preserva os tokens existentes por meio de backfill; access tokens antigos serão renovados no próximo 401 usando o refresh token atual.

## Release e verificação

1. Execute CI: `dotnet build FiscalGuard.sln -c Release`, `dotnet test FiscalGuard.sln -c Release` e `npm ci && npm run build` em `frontend/`.
2. Aplique o bundle de migrations após backup e antes do rollout da API.
3. Publique a API com as variáveis obrigatórias e o frontend em hospedagem HTTPS estática/CDN.
4. Verifique `GET /health/live` e `GET /health/ready`; readiness deve responder unhealthy se o banco estiver indisponível.
5. Teste login, refresh, logout e confirmação de que a sessão revogada recebe 401.
6. Cadastre um CNPJ de teste, consulte-o duas vezes, verifique atualização de dados, resolução histórica, score e e-mail de alerta. Teste também a indisponibilidade do provedor e do SMTP.
7. Confirme logs, alertas operacionais, backup automático, restauração e retenção de dados.

## Limites que precisam ser aceitos antes da abertura

- O monitoramento fiscal atualmente usa informações cadastrais públicas e regras determinísticas. Não declarar conformidade total, ausência de débitos ou regularidade de obrigações autenticadas.
- O radar e a classificação de relevância são filtros determinísticos, não um modelo de IA; a triagem precisa manter fonte oficial, publicação e explicação visíveis.
- Recuperação de senha, aceite de convites e cobrança recorrente ainda não formam um ciclo de produção completo. Desative/oculte os respectivos caminhos até completar os fluxos e validar e-mail e política comercial.
- Defina termos de uso, aviso de privacidade, base legal, retenção e canal para titulares antes de inserir carteiras reais. Dados de contato de clientes e snapshots consultados exigem controle de acesso e política de retenção.
- O código configura QuestPDF em Community License. Valide a elegibilidade da entidade operadora ou adquira a licença comercial aplicável antes de vender o serviço.
- Esta configuração não escolhe um provedor de hospedagem nem publica recursos: domínio, certificados, secrets, SMTP e PostgreSQL precisam existir no ambiente contratado.
