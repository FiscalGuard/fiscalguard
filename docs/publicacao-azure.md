# Publicacao Azure para apresentacao do TCC

Aplicativo: https://fiscalguard.azurewebsites.net
Grupo de recursos: fiscalguard-tcc (Brazil South).
App Service: fiscalguard, plano Linux F1.
PostgreSQL Flexible Server: fiscalguard-tcc-db-758a9, B1ms, 32 GB.

O frontend e a API ficam no mesmo site. O build de producao usa URLs relativas para a API.
O App Service recebe um pacote Linux self-contained porque o runtime .NET 8 gerenciado nao esta disponivel.

## Publicacao automatica pela master

Ao enviar commits para master, o GitHub Actions executa os testes, compila o frontend e publica a API com o frontend no App Service existente.
Acompanhar em https://github.com/FiscalGuard/fiscalguard/actions.
Tambem e possivel executar manualmente em Actions > Publicar FiscalGuard na Azure > Run workflow, selecionando master.

A autenticacao utiliza OpenID Connect com a identidade fiscalguard-github-deploy.
A identidade tem permissao Website Contributor no aplicativo fiscalguard. A permissao no aplicativo anterior fiscalguard-tcc-758a9 foi mantida durante a transicao.
A credencial federada aceita apenas o repositorio FiscalGuard/fiscalguard na branch master.
As variaveis AZURE_CLIENT_ID, AZURE_TENANT_ID e AZURE_SUBSCRIPTION_ID ficam em Settings > Secrets and variables > Actions > Variables.
Esses identificadores nao sao senhas. As credenciais do banco permanecem no App Service.

A publicacao mantem o banco existente. Mudancas de schema exigem migrations EF Core versionadas; elas sao aplicadas na inicializacao.
Se testes ou build falharem, a etapa de deploy nao executa. Uma falha depois de iniciado o deploy pode exigir republicar uma versao anterior.
Para voltar uma alteracao, reverter o commit e enviar o revert para master.

## Publicacao manual de contingencia

1. Em frontend, executar npm ci e npm run build.
2. Na raiz, executar:

```powershell
dotnet publish src/FiscalGuard.Api/FiscalGuard.Api.csproj -c Release -r linux-x64 --self-contained true -p:UseAppHost=true -o .tmp/azure-publish
Copy-Item frontend/dist .tmp/azure-publish/wwwroot -Recurse -Force
Compress-Archive .tmp/azure-publish/* .tmp/azure-fiscalguard.zip -Force
az webapp deploy -g fiscalguard-tcc -n fiscalguard --src-path .tmp/azure-fiscalguard.zip --type zip
```

Inicializacao do App Service:

```sh
chmod +x /home/site/wwwroot/FiscalGuard.Api && /home/site/wwwroot/FiscalGuard.Api
```

## Configuracao

As credenciais ficam nas configuracoes do App Service, nunca no Git:
ConnectionStrings__DefaultConnection (com SSL Mode=Require), Cors__AllowedOrigins__0=https://fiscalguard.azurewebsites.net e Jwt__Secret. PGHOST deve ficar vazio quando a connection string for a fonte de configuracao.
Database__ApplyMigrations=true aplica as migrations ao iniciar.
Database__SeedDemo=true cria os dados de demonstracao e o acesso descrito no README.
O PostgreSQL permite conexoes de servicos Azure; nao permite indiscriminadamente qualquer IP da internet.

## Demonstracao e custos

A conta demo do README e compartilhada e usa dados de demonstracao. Nao inserir informacoes pessoais ou fiscais confidenciais nessa conta.
O plano F1 possui cotas e pode suspender a aplicacao. Abrir e testar o sistema antes da apresentacao.
O PostgreSQL e tarifado: cobertura depende da franquia e creditos restantes da assinatura estudante.
Acompanhar os custos no portal e excluir os recursos quando nao forem mais necessarios, apos salvar os dados desejados.
Os arquivos Dockerfile e render.yaml sao uma alternativa de hospedagem, nao usados nesta implantacao Azure.

## Modo de demonstracao sem SMTP

Demo__Enabled=true permite iniciar a demonstracao sem SMTP configurado. Nesse caso, o job de entrega de e-mails nao e agendado e as notificacoes pendentes nao sao marcadas como enviadas. Se Smtp__Host estiver configurado, remetente e TLS continuam obrigatorios. Em producao comercial, desabilitar Demo__Enabled e configurar SMTP real.

ASPNETCORE_FORWARDEDHEADERS_ENABLED=true permite reconhecer HTTPS no proxy do App Service.
