# Etapa 3 — Gestão de casos auditáveis

## Objetivo

Transformar os sinais fiscais em trabalho rastreável para o escritório: cada caso pode ter responsável, prazo, decisão profissional e anotações, com registro das alterações feitas por usuários e pelas consultas automáticas.

## Fluxo na aplicação

- Na aba **Auditoria e recomendações** do dossiê da empresa, o contador abre um caso, atribui um membro ativo da equipe, define prazo, documenta decisão e acompanha o histórico.
- Em **Pendências**, a equipe encontra os casos da carteira, filtra por status e usa o mesmo fluxo de acompanhamento.
- O PDF individual inclui o estado do caso, responsável, prazo, decisão e última anotação disponíveis no momento da emissão.
- Para concluir ou desconsiderar um caso pelo fluxo novo, é obrigatório registrar a decisão profissional.
- A rotina automática marca como resolvido um sinal que deixa de aparecer após consulta pública bem-sucedida e reabre o caso se o sinal voltar. Esses eventos ficam identificados como automáticos.

## API

- `GET /api/issues`: lista casos da organização autenticada, ordenados por prazo e severidade.
- `GET /api/issues/{id}`: retorna dados e trilha de auditoria do caso.
- `PATCH /api/issues/{id}/case`: atualiza status, responsável, prazo, decisão e anotação.
- `PATCH /api/issues/{id}/status`: mantido para compatibilidade com clientes anteriores.
- `GET /api/companies/{id}/issues`: lista casos vinculados à empresa.
- `GET /api/companies/{id}/audit`: parecer individual, recomendações e registro de casos.
- `GET /api/companies/{id}/audit/report`: PDF individual com os dados de acompanhamento.

## Integridade e escopo

Todas as leituras e gravações são limitadas à organização do usuário autenticado. O responsável precisa ser membro ativo do mesmo escritório. A trilha guarda autor, status, responsável, prazo, decisão e anotação registrados em cada alteração. As consultas automáticas não recebem identidade de usuário e são identificadas como rotina do sistema.

## Banco de dados

A migration `20261117150000_IssueCaseManagement` acrescenta prazo e decisão ao caso, snapshots de auditoria e índice por organização/prazo. Ao iniciar a API, a rotina de migrations já existente aplica a atualização pendente do banco.

## Estados e limites

Os sinais exibidos são evidências e recomendações de acompanhamento; a decisão final continua sendo do profissional contábil. A resolução automática significa que o sinal não foi retornado por uma nova consulta bem-sucedida, e não certifica regularidade fiscal nem apaga a decisão ou histórico anterior.
