# FiscalGuard Tech - Arquitetura do Radar Fiscal e Regulatório

## Objetivo

O radar regulatório deixa de ser apenas uma tela de notícias e passa a funcionar como um motor auditável de inteligência fiscal. A proposta é unir fontes oficiais, evidências públicas, perfil da carteira e regras explicáveis para responder três perguntas:

1. Qual fato oficial foi identificado?
2. Quais empresas da carteira podem ser impactadas?
3. Que ação preventiva o escritório contábil deve priorizar?

## Entrega implementada nesta etapa

### 1. Diagnóstico das fontes

Cada atualização do radar registra a execução por fonte consultada:

- fonte;
- sucesso ou falha;
- quantidade de documentos lidos;
- quantidade de documentos aceitos pelo filtro fiscal;
- tempo de resposta;
- mensagem técnica ou erro.

Isso evita a tela vazia sem explicação. Se o radar não trouxer alertas, o usuário consegue saber se as fontes falharam, se responderam sem documentos ou se os documentos foram descartados pelos filtros.

### 2. Persistência das evidências

As publicações normalizadas agora são salvas em `RegulatoryDocuments`. O registro guarda:

- identificador externo;
- fonte oficial;
- título;
- resumo;
- URL pública;
- tema fiscal;
- nível de impacto;
- justificativa;
- impacto para o cliente;
- ação sugerida;
- texto pesquisável;
- data de publicação.

Isso permite histórico, auditoria e futuras telas de busca sem depender apenas da memória/cache.

### 3. Cruzamento com a carteira

O motor cria cruzamentos em `RegulatoryMatches`, relacionando documento oficial e empresa impactada. O score inicial é baseado em regras auditáveis:

- regime tributário;
- indício de Simples Nacional;
- indício de MEI;
- CNAE principal;
- tags internas da empresa;
- segmento operacional;
- perfil fiscal monitorado;
- temas fiscais amplos.

Cada cruzamento retorna motivo, termos encontrados e nota de aderência.

### 3.1 Perfil operacional da empresa

O cadastro da empresa agora possui dois campos adicionais para curadoria contábil:

- **Segmento operacional**: comércio/varejo, serviços, indústria, transporte/logística, saúde, educação, tecnologia, construção e alimentação.
- **Perfil fiscal monitorado**: texto livre para sinais como Simples, MEI, folha, NFS-e, ICMS ST, SPED, DCTFWeb ou outras rotinas acompanhadas pelo escritório.

Esses dados enriquecem o matching do radar. Por exemplo, uma notícia sobre NFS-e ganha mais aderência para empresas de serviços; uma pauta de ICMS ganha mais aderência para comércio, indústria e transporte; temas de eSocial/DCTFWeb ganham força para clientes com perfil de folha.

### 3.2 Taxonomia fiscal auditável

A inteligência de cruzamento agora também está documentada em uma taxonomia fiscal própria, exposta pelo endpoint `GET /api/regulatory-radar/taxonomy`.

Essa taxonomia descreve:

- quais segmentos operacionais são reconhecidos;
- quais termos do cadastro ativam cada segmento;
- quais termos regulatórios são relevantes para cada segmento;
- qual valor de negócio aquele cruzamento entrega;
- como o contador deve usar esse perfil na carteira.

Segmentos iniciais cobertos:

- comércio e varejo: ICMS, NF-e, mercadorias, estoque e substituição tributária;
- prestação de serviços: ISS, NFS-e, prefeitura, retenções e rotinas municipais;
- indústria: IPI, insumos, SPED, ICMS, CBS e IBS;
- transporte e logística: CT-e, MDF-e, frete e ICMS;
- MEI: SIMEI, DAS, limite e exclusão;
- Simples Nacional e PMEs: CGSN, parcelamento, DAS, exclusão e obrigações do Simples;
- folha e encargos: eSocial, DCTFWeb, FGTS, INSS e EFD-Reinf;
- construção civil: obra, retenções, CNO/CEI, ISS/NFS-e e INSS.

Na demonstração, isso deixa claro que o FiscalGuard não é apenas um leitor de notícias: ele interpreta fontes oficiais dentro do contexto da carteira, com regras rastreáveis e explicáveis.

### 4. Correções de robustez nas integrações

O leitor de RSS foi ajustado para suportar feeds com namespaces diferentes, e a consulta da Câmara dos Deputados força resposta JSON. Isso reduz casos em que o navegador mostra XML ou o feed muda levemente o formato.

### 5. Senado Federal - Dados Abertos

O radar também consulta o Senado Federal por meio da API pública de Dados Abertos Legislativos. Essa fonte complementa a Câmara dos Deputados ao trazer matérias/processos legislativos do Senado e do Congresso Nacional.

Como a própria documentação do Senado informa que alguns serviços estão em remodelagem ou depreciação, a implementação usa fallback entre a listagem nova de processos e a pesquisa básica de matérias. O diagnóstico da fonte mostra quando a consulta funcionou, quantos itens foram lidos e quantos passaram pelos filtros fiscais.

### 6. Experiência na tela

A tela do radar passa a exibir:

- indicadores de documentos lidos e aceitos;
- evidências salvas;
- cruzamentos atuais e históricos;
- diagnóstico por fonte;
- explicação do modelo de matching;
- score de aderência por empresa.

### 7. Fontes oficiais e cobertura

Foi adicionada uma tela operacional para acompanhar a saúde das integrações oficiais. Ela consome `GET /api/regulatory-radar/sources` e não chama fontes externas diretamente; a página lê o histórico persistido em `RegulatorySourceRuns`.

Essa visão mostra:

- fontes mapeadas;
- fontes operando, em atenção ou com falha;
- última execução e último sucesso;
- documentos lidos e aceitos na última execução;
- taxa de sucesso em 30 dias;
- tempo médio de resposta;
- última mensagem técnica ou erro.

Para demonstração, essa tela reforça transparência: quando não há alertas, o contador consegue entender se as fontes foram consultadas, se responderam sem conteúdo fiscal relevante ou se houve indisponibilidade.

### 8. Auditoria individual e relatório PDF

A auditoria está integrada ao dossiê de cada empresa, na aba **Auditoria e recomendações**. O endpoint `GET /api/companies/{id}/audit` retorna o parecer individual, e `GET /api/companies/{id}/audit/report` gera o relatório PDF.

Essa visão consolida dados públicos, pendências, score de risco e sinais regulatórios para responder o que importa ao escritório:

- se a empresa está conforme, em atenção, crítica ou ainda não avaliada;
- quais pendências precisam de ação;
- qual é o parecer de conformidade da empresa;
- quais recomendações podem ser apresentadas ao cliente;
- qual evidência sustenta cada recomendação;
- quais sinais regulatórios recentes reforçam a orientação.

O PDF apresenta identificação do CNPJ, situação de conformidade, indicadores de risco, dados públicos, plano de ação, recomendações e suas origens, fontes e limites da análise. A logo FiscalGuard é incluída no cabeçalho, com paginação e identidade visual própria. O relatório é um documento de triagem profissional, não uma certidão fiscal.

O gerador usa QuestPDF. A aplicação está configurada com a licença Community; o uso sem custo depende de a organização atender aos critérios de elegibilidade definidos pelo fornecedor. Organizações fora desses critérios precisam adquirir a licença adequada.

## Próximas etapas recomendadas

1. Adicionar coletores para novas fontes oficiais, começando por Senado Federal e Diário Oficial da União quando houver configuração válida de acesso.
2. Adicionar coletor do Diário Oficial da União via INLabs ou mecanismo oficial equivalente, observando requisitos de acesso e disponibilidade.
3. Persistir a taxonomia fiscal em banco para permitir edição administrativa por escritório ou por curadoria central.
4. Adicionar IA como camada assistida para resumir publicações e sugerir tags, mantendo a fonte oficial e as regras como evidência principal.
5. Criar relatórios em PDF a partir das evidências regulatórias e dos cruzamentos por cliente.
