# Planejamento — Cuidados Financeiros

Aplicação web para registrar, acompanhar e planejar as finanças pessoais de um usuário ou as finanças compartilhadas de uma família. Os registros são manuais. O produto exclui integrações bancárias, inteligência artificial, Open Finance e pagamentos externos. A ação de registrar pagamento de fatura descreve um pagamento já efetuado pelo usuário.

O [modelo financeiro](modelo-financeiro.md) define os efeitos de cada operação e o [registro de decisões](decisoes-arquiteturais.md) documenta as escolhas e seus custos. O [guia da fundação](fundacao.md) registra a configuração da aplicação. Os guias dos [cadastros financeiros](cadastros-financeiros.md) e das [movimentações](movimentacoes.md) registram o recorte de caixa implementado na fase 2.

## Requisitos funcionais

| ID | Capacidade | Comportamento esperado |
| --- | --- | --- |
| RF-01 | Identidade e espaço financeiro | Criar conta, confirmar e-mail, autenticar, recuperar acesso e criar um espaço pessoal privado na ativação da conta. Criar espaços familiares e alternar o espaço ativo. |
| RF-02 | Compartilhamento familiar | Gerar link temporário vinculado ao e-mail confirmado, administrar convites, alterar permissões, revogar acessos e transferir a propriedade. Identificar os responsáveis pelos lançamentos e preservar o histórico. Membros ativos veem os dados do espaço conforme seu papel. |
| RF-03 | Contas e carteiras | Cadastrar contas bancárias, dinheiro e carteiras digitais com saldo de abertura, acompanhar extrato e saldo, corrigir diferenças identificadas manualmente e arquivar contas elegíveis. |
| RF-04 | Receitas e despesas | Registrar ocorrências previstas ou realizadas, com descrição, valor, conta, categoria, competência e datas pertinentes. Filtrar e marcar previsões como realizadas com valor e data efetivos. Cancelar previsões e corrigir operações efetivadas com histórico. |
| RF-05 | Transferências | Planejar ou efetivar transferência entre contas distintas do mesmo espaço, com saída e entrada atômicas. Associar tarifa opcional como despesa categorizada. |
| RF-06 | Categorias e subcategorias | Criar, renomear e arquivar categorias de receita ou despesa e um nível de subcategorias. Preservar referências históricas e prover filtro pela categoria pai. |
| RF-07 | Cartões e parcelamentos | Cadastrar cartão, limite informativo e ciclo. Registrar compras à vista ou parceladas, atribuir parcelas às faturas e registrar estornos e cancelamento de parcelas futuras conforme o ocorrido. |
| RF-08 | Faturas | Mostrar itens, fechamento, vencimento, situação e saldo devedor. Fechar faturas, registrar pagamentos integrais e estornar pagamentos incorretos. Exibir créditos vinculados. |
| RF-09 | Recorrências | Criar séries de receitas, despesas e assinaturas em conta ou cartão. Aceitar frequências semanais, quinzenais, mensais, bimestrais, trimestrais, semestrais, anuais e personalizadas. Limitar por data ou quantidade. Gerar previsões, ajustar ou pular uma ocorrência, editar as futuras, pausar, reativar ou encerrar a série. |
| RF-10 | Orçamentos | Definir limites mensais geral e por categoria, acompanhar consumo e comprometimento por competência, sinalizar aproximação e excedente, consultar históricos e replicar limites do mês anterior. |
| RF-11 | Metas | Definir objetivo, descrição, prazo opcional e prioridade, contribuir e retirar reservas virtuais em contas e acompanhar histórico, progresso e necessidade mensal. |
| RF-12 | Calendário financeiro | Exibir receitas, despesas, transferências, recorrências, faturas e atrasos com filtros por conta e categoria, visão mensal e lista. Dar acesso às confirmações manuais elegíveis. |
| RF-13 | Projeção de saldo | Projetar o saldo por dia ou mês, com horizontes de 3, 6 ou 12 meses, sobre caixa realizado e compromissos pendentes das contas selecionadas. Mostrar atrasados separadamente, períodos deficitários, comprometimento da renda e premissas. |
| RF-14 | Dashboard | Mostrar a posição atual de caixa e crédito, saldo previsto, resultado mensal por competência, contas pendentes e atrasadas, faturas, comprometimento futuro e listas com acesso ao detalhe. Permitir selecionar o mês de análise. Expor a base e a referência temporal de cada grupo. Exibir reservas, orçamentos e metas conforme a implementação dos módulos. |
| RF-15 | Relatórios | Analisar receitas, despesas, comparativos, patrimônio, economia, comprometimento, previsões e parcelamentos. Aplicar filtros por período, conta, cartão, categoria, situação, tipo e regime. Exportar os mesmos recortes em CSV ou Excel. |

## Requisitos não funcionais

As metas de desempenho e recuperação são hipóteses iniciais de dimensionamento. A primeira implantação deve confirmar a carga esperada e registrar a medição junto aos resultados dos testes.

| ID | Requisito | Condição a verificar |
| --- | --- | --- |
| RNF-01 | Segurança e isolamento | HTTPS, autenticação por cookie seguro, proteção antifalsificação nas mutações, expiração e limitação de tentativas nos fluxos de identidade e convite. Autorizar leitura e escrita por usuário, espaço e permissão, incluindo rotas diretas, downloads e trabalhos internos. Revogação vale nas solicitações seguintes. |
| RNF-02 | Integridade financeira | Usar `decimal` e PostgreSQL `numeric(19,2)`, validação de duas casas nos dados de entrada, transações para comandos compostos, proteções sob concorrência e chaves de idempotência persistidas. Movimentos efetivados preservam o histórico. |
| RNF-03 | Localização e acessibilidade | Interface `pt-BR`, valores em BRL, formatos locais de moeda e data. Permitir uso por teclado, foco visível e rótulos de campo. Apresentar dados dos gráficos em tabela acessível e usar texto ou símbolos junto às cores de situação. Validar os fluxos principais em larguras de 360 e 1280 px. |
| RNF-04 | Desempenho | Em ambiente representativo, com 50 mil movimentos no espaço e 10 sessões concorrentes, atingir p95 de até 2 s para dashboard e extrato mensal e até 3 s para projeção de 90 dias. Medir do envio HTTP ao recebimento da resposta, após aquecimento, sem contar exportações. Paginar listagens e limitar janelas de consulta e exportação. |
| RNF-05 | Recuperação e operação | Fazer backup diário com acesso restrito, testar restauração antes da primeira publicação e trimestralmente, e demonstrar perda máxima de 24 h de dados e retorno em até 4 h no cenário testado. Registrar processo de aplicação de migrations e recuperação. |
| RNF-06 | Privacidade e auditoria | Auditar comandos financeiros e alterações de acesso com ator, ação, recurso, resultado efetivado e instante UTC. Restringir a consulta de auditoria de acesso ao proprietário. Omitir valores, descrições financeiras, credenciais e tokens de logs e telemetria. Guardar somente metadados do cartão, com últimos quatro dígitos opcionais. |
| RNF-07 | Manutenibilidade | Usar testes xUnit de domínio, integração HTTP e PostgreSQL real. Exercitar migrations, integridade referencial, operações concorrentes, reprocessamento e falhas parciais. Indexar consultas pelo espaço e revisar regressões com dados fictícios. |

## Arquitetura proposta

**Um processo ASP.NET Core MVC e um banco PostgreSQL.** Razor entrega as páginas, Bootstrap organiza a interface e Chart.js consome séries já calculadas no servidor. Usar C#, .NET 10 LTS, ASP.NET Core Identity e EF Core 10 com Npgsql 10, em patches compatíveis e suportados. A linha .NET 10 tem suporte oficial até 14/11/2028. Adotar PostgreSQL 18 com atualização de manutenção da linha. [Política de suporte do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Notas do provedor Npgsql 10](https://www.npgsql.org/efcore/release-notes/10.0.html) · [Política de versões do PostgreSQL](https://www.postgresql.org/support/versioning/)

| Módulo | Responsabilidade e integrações |
| --- | --- |
| Identidade e Espaços | Identity, sessão, associação, convites, papéis e autorização. Entrega o contexto do espaço aos demais módulos. |
| Movimentações | Contas e carteiras, categorias, receitas, despesas, transferências, ajustes, movimentos de caixa e realização de previsões. Recebe de Cartões e de Metas operações que afetam contas e reservas dentro da transação do caso de uso. |
| Cartões e Faturas | Cartões, ciclos, compras, parcelas, faturas, créditos e pagamentos. É fonte das despesas de cartão por competência e das obrigações a pagar. |
| Planejamento | Séries recorrentes, orçamentos e metas. Cria previsões no módulo de Movimentações, lê competência para orçamentos e administra os vínculos das reservas de metas. |
| Consultas | Dashboard, calendário, projeção, relatórios, CSV e Excel. Usa consultas parametrizadas e projeções de leitura com filtro por espaço. |

Controllers e áreas MVC recebem formulários, validam entrada e chamam serviços de aplicação por caso de uso. Os serviços compõem autorização, regras de domínio, persistência e fronteira transacional. Entidades e serviços de domínio guardam invariantes financeiras. Um `DbContext` com mapeamentos por módulo permite transações envolvendo caixa, cartão e metas. Identidade e finanças podem compartilhar o contexto inicial. Cada módulo usa contratos internos explícitos para comandos de outros módulos. Consultas podem ler projeções conjuntas para gerar totais consistentes, sem gravar nelas.

Um serviço hospedado no mesmo processo materializa recorrências e fecha ciclos vencidos. Ele busca dados por espaço e registra a execução por chave de negócio no banco. O comando interativo também atualiza ciclos e previsões quando sua correção depende da execução, permitindo recuperação depois de indisponibilidade. Usar consultas e índices do banco para leituras, com o mesmo dia de referência e uma visão consistente dos dados ao compor totais. Aplicar migrations em etapa controlada do deploy com credenciais separadas das usadas pelo processo web.

## Navegação

| Entrada | Páginas e ações |
| --- | --- |
| Área pública | Entrar, criar conta, confirmar e-mail, recuperar acesso, aceitar convite. |
| Seletor de espaço | Acessar espaços autorizados, trocar de espaço e criar espaço familiar. Mantém o espaço identificado na página de destino. |
| Início | Dashboard do espaço, indicadores e acesso a detalhes. |
| Lançamentos | Extrato com filtros e ações de receita, despesa e transferência. Acesso a recorrências e a categorias e subcategorias. |
| Contas | Lista de contas e carteiras, detalhe, extrato, saldo de abertura e ajuste. |
| Cartões | Lista, detalhe, compra, faturas, parcelas, estornos e registro de pagamento. |
| Planejamento | Orçamentos, metas, calendário e projeção de saldo. |
| Relatórios | Seleção da base, filtros pertinentes, detalhamento e exportação. |
| Configurações | Preferências do perfil, membros e auditoria de acesso conforme papel. |

Em telas pequenas, usar menu recolhível e ação de lançamento acessível a quem pode escrever. Ao alternar de espaço a partir de um detalhe, abrir a tela inicial do espaço selecionado, preservando apenas preferências de interface que independam do espaço.

## Roadmap de implementação

| Fase | Entrega | Porta de aceitação |
| --- | --- | --- |
| 1. Base e espaços | Projeto MVC, configuração PostgreSQL, Identity, espaço pessoal e familiar, autorização, convite, papéis, auditoria e navegação básica. | CA-01, CA-02 e testes HTTP de isolamento em leitura e escrita. |
| 2. Caixa e categorias | Contas, abertura, categorias, receitas, despesas, previsões, transferências, ajustes e correções. Extrato e dashboard inicial. | CA-03 a CA-06 e CA-16, com testes transacionais no PostgreSQL. |
| 3. Cartões | Cadastro, compras, parcelas, ciclos, faturas, pagamentos, estornos e créditos. | CA-07 a CA-10, incluindo fechamento e pagamentos concorrentes. |
| 4. Planejamento | Recorrências, orçamentos, metas, calendário e projeção. | CA-11 a CA-14 e CA-20, incluindo recuperação de execução interrompida e cruzamento com dados de cartões. |
| 5. Relatórios e publicação | Dashboard completo, relatórios, CSV e Excel, validação responsiva, carga, restauração e execução das migrations. | CA-15 a CA-19 e reexecução dos critérios anteriores. |

## Critérios de aceitação

| ID | Cenário verificável | Requisitos |
| --- | --- | --- |
| CA-01 | Ao concluir cadastro e confirmação, existe um único espaço pessoal privado. Em outro espaço, tentativa por URL direta, formulário com IDs alterados ou exportação não retorna dados nem produz alteração. O seletor lista apenas espaços disponíveis ao usuário. | RF-01, RNF-01 |
| CA-02 | Apenas o usuário autenticado com o e-mail confirmado do convite pode aceitá-lo, uma única vez e dentro da validade. Convites revogados e substituídos são recusados. O visualizador pode consultar e o editor pode gravar operações financeiras. Ao revogar o acesso, a próxima solicitação com a sessão anterior é recusada e o histórico conserva a autoria. Uma transferência de propriedade mantém exatamente um proprietário. | RF-02, RNF-01, RNF-06 |
| CA-03 | Uma conta com abertura de R$ 100,00 e uma despesa prevista de R$ 30,00 exibe R$ 100,00 de saldo realizado. Ao confirmar a despesa por R$ 29,50, exibe R$ 70,50 de saldo, conserva a previsão original e retira a ocorrência da projeção pendente. | RF-03, RF-04, RNF-02 |
| CA-04 | Ao transferir R$ 50,00 de A para B com taxa de R$ 2,00, A diminui R$ 52,00, B aumenta R$ 50,00, e o saldo consolidado e as despesas refletem apenas R$ 2,00 de saída líquida. Uma falha ao gravar qualquer perna deixa ambos os saldos intactos. | RF-05, RNF-02 |
| CA-05 | Arquivar conta ou categoria preserva seu histórico. Uma conta com saldo, reserva ou previsão pendente não pode ser arquivada. Novos lançamentos rejeitam categorias arquivadas e associações de tipo ou espaço incompatível. | RF-03, RF-06 |
| CA-06 | Corrigir uma despesa de R$ 30,00 para R$ 25,00 registra a inversão, conserva o valor original no histórico e deixa uma saída líquida de R$ 25,00. Em concorrência, apenas uma correção da mesma operação é aceita. | RF-04, RNF-02, RNF-06 |
| CA-07 | Uma compra de R$ 100,00 em três vezes gera parcelas de R$ 33,34, R$ 33,33 e R$ 33,33 em três ciclos e nenhuma saída de caixa. O comprometimento de cada parcela é do mês de vencimento da fatura. Uma compra de data elegível registrada após o fechamento segue para o primeiro ciclo aberto elegível, com a data da compra preservada. | RF-07, RF-08, RNF-02 |
| CA-08 | Uma fatura de R$ 100,00 recebe pagamento integral. O caixa cai R$ 100,00, a obrigação é quitada e o limite é liberado. A despesa permanece nas compras. Tentativas concorrentes produzem um pagamento ativo e valor diferente do saldo é rejeitado. | RF-08, RNF-02 |
| CA-09 | Reexecutar o fechamento do mesmo ciclo preserva uma fatura e um conjunto de itens. Reverter um pagamento de fatura já quitada restabelece a obrigação, mantém o fechamento e registra a contrapartida no caixa. | RF-08, RNF-02, RNF-06 |
| CA-10 | Estorno confirmado após o fechamento aparece como crédito categorizado em ciclo aberto elegível sem alterar a fatura fechada. Se uma fatura fechar com crédito de R$ 20,00 e a seguinte tiver R$ 50,00 em compras, a obrigação seguinte é R$ 30,00 e o crédito transportado não reduz as despesas novamente. | RF-07, RF-08 |
| CA-11 | Uma série mensal ancorada no dia 31 gera fevereiro no último dia e retorna ao dia 31 em março. Duas execuções paralelas geram uma ocorrência por sequência. Um lote interrompido retoma sem duplicidades. Editar, pausar ou encerrar a série conserva ocorrências realizadas e exceções manuais. Uma compra recorrente prevista compõe o vencimento estimado uma vez e passa a integrar a fatura registrada após confirmação manual. | RF-09, RNF-02 |
| CA-12 | Em orçamento mensal de R$ 500,00 com R$ 120,00 consumidos e R$ 80,00 previstos, restam R$ 380,00 realizados e R$ 300,00 projetados. Um gasto na subcategoria compõe o total da categoria pai sem duplicar no consolidado. Aporte à meta altera reserva e disponibilidade, e o saldo total permanece igual. | RF-10, RF-11 |
| CA-13 | Calendário mostra a fatura como obrigação no vencimento e permite consultar suas parcelas no detalhe. A projeção considera a fatura de R$ 100,00 em aberto uma vez. Se estiver vencida, simula a saída hoje com identificação do atraso. Uma fatura quitada sai da projeção. | RF-12, RF-13 |
| CA-14 | Transferência futura de R$ 80,00 aparece como saída na projeção da origem e entrada na do destino. A contribuição das duas pernas na projeção conjunta é zero. Uma fatura sem conta indicada aparece na projeção consolidada e nos compromissos sem conta. | RF-13 |
| CA-15 | Com saldo de abertura, transferência, compra parcelada e pagamento de fatura no conjunto de teste, os totais do dashboard, relatórios e exportações conferem com o detalhamento na mesma base, período e espaço. CSV e Excel preservam a apresentação dos valores BRL e protegem os campos de texto contra fórmulas. | RF-14, RF-15 |
| CA-16 | Repetir a mesma chave e conteúdo de criação retorna a mesma operação; reutilizar a chave com conteúdo diferente retorna conflito. Dois gastos de valor e data iguais com chaves distintas são permitidos após o aviso de semelhança, quando aplicável. | RF-04, RF-05, RNF-02 |
| CA-17 | Os fluxos principais funcionam com teclado e nas larguras previstas. Datas, moeda e estados são legíveis em português brasileiro, e os mesmos dados dos gráficos podem ser consultados em tabela. As três consultas de referência atingem o p95 definido. | RNF-03, RNF-04 |
| CA-18 | Uma restauração em ambiente de teste atende aos objetivos de perda e tempo de recuperação, e uma sequência de migrations sobre banco com dados preserva saldos, faturas e relacionamentos. | RNF-05, RNF-07 |
| CA-19 | Pagamentos, estornos, correções, convites, papéis e revogações efetivados geram auditoria. Uma falha forçada antes do commit deixa operação e auditoria financeira sem alteração. Logs da aplicação omitem os campos sensíveis indicados. | RNF-06, RNF-07 |
| CA-20 | Uma conta com R$ 100,00 de saldo e R$ 80,00 reservados recebe uma saída realizada de R$ 50,00. O saldo cai para R$ 50,00, a reserva cai para R$ 50,00 e o resgate de R$ 30,00 fica associado à saída na auditoria. A projeção parte de R$ 50,00 de caixa, com a disponibilidade atual indicada como R$ 0,00. | RF-11, RF-13, RNF-02, RNF-06 |
| CA-21 | Na publicação privada, exigir um UUID válido. Somente o proprietário confirmado entra. Recusar sessão de outra conta, cadastro, convites, demonstração e recuperação web. Provisionar uma única vez em banco vazio e recuperar pelo console. Ensaiar o backup criptografado e validar o agendamento no host. | RNF-01, RNF-05, RNF-06 |
| CA-22 | Com convites familiares ativados no perfil privado, aceitar cadastro apenas com link válido de um espaço familiar do proprietário e o e-mail previsto. Permitir Editor ou Visualizador. Bloquear acesso convidado ao espaço pessoal e encerrar o acesso após remoção. Manter cadastro público e demonstração fechados. | RNF-01, RNF-06 |
