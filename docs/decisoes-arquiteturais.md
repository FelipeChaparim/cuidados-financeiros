# Decisões arquiteturais

As decisões abaixo compõem o plano inicial, registrado em 10/12/2026. Revisões devem identificar a decisão substituída, os motivos da mudança e os critérios de aceitação afetados. Consulte o [planejamento](planejamento.md) e o [modelo financeiro](modelo-financeiro.md).

## ADR-001 — Monólito modular em .NET 10 LTS

**Contexto.** A aplicação concentra operações de baixa complexidade operacional, com atos que precisam confirmar dados de mais de um módulo em conjunto.

**Decisão.** Usar um deploy ASP.NET Core MVC com C#, Razor, Identity, EF Core 10 e Npgsql 10 sobre PostgreSQL 18. Usar Bootstrap para componentes responsivos, Chart.js para visualização e xUnit para testes. Manter um contexto de persistência inicial com mapeamentos por módulo e contratos internos explícitos. Aplicar patches suportados e revisar a linha LTS na preparação de upgrades. [Política de suporte do .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) · [Notas do provedor Npgsql 10](https://www.npgsql.org/efcore/release-notes/10.0.html) · [Política de versões do PostgreSQL](https://www.postgresql.org/support/versioning/)

**Consequências.** O deploy e as transações permanecem simples. Os módulos compartilham a infraestrutura de persistência e dependem de disciplina para preservar suas fronteiras e a responsabilidade sobre escritas. Evoluir índices, consultas e divisão interna a partir de gargalos observados. Validar RNF-04 e RNF-07 na fase de publicação.

## ADR-002 — Isolamento por espaço com autorização por associação

**Contexto.** A mesma identidade pode participar de espaços pessoais e familiares com permissões diferentes. Um erro de referência cruzada ameaça a privacidade e a integridade de saldos.

**Decisão.** Usar espaço explícito na rota, autorização de recursos por associação ativa e papel, filtros nas consultas e chaves estrangeiras compostas para referências financeiras. Adotar acesso integral aos dados de um espaço compartilhado conforme o papel. Permissões são decididas no servidor em cada solicitação e escritas se coordenam com revogações. Movimentos entre caixas de espaços diferentes ficam fora da transferência interna do produto.

**Consequências.** O usuário alterna espaços sem trocar de identidade e o banco rejeita relacionamentos financeiros que os cruzam. A aplicação precisa validar o escopo em todo ponto de entrada, incluindo exportações, tarefas e vínculos indiretos. Testes de integração cobrem acesso por ID, concorrência com revogação e troca de proprietário. Validar CA-01 e CA-02.

## ADR-003 — Caixa derivado de movimentos e valores monetários decimais

**Contexto.** Saldos editáveis e sobrescrita de registros prejudicam a conferência, sobretudo após correções e transferências.

**Decisão.** Representar intenções e confirmações em operações financeiras e derivar o caixa de movimentos confirmados e assinados. Usar BRL, `decimal` e `numeric(19,2)`. Preservar o histórico com inversão vinculada, substituição ou ajuste de conciliação, conforme a origem. Tratar a reserva de meta como movimento virtual vinculado a uma conta. Uma transferência de principal dá origem a duas pernas atômicas, mais um componente de despesa quando houver tarifa.

**Consequências.** Os saldos podem ser reproduzidos e uma única operação permite conferir os efeitos no extrato. Consultas agregadas precisam de índices e do mesmo critério de data, conta e estado. Saldos materializados são uma evolução condicionada à medição de desempenho e a um mecanismo de conferência com os movimentos de origem. Validar CA-03 a CA-06, CA-12 e CA-20.

## ADR-004 — Competência das parcelas e caixa das faturas

**Contexto.** Compra parcelada, fechamento, pagamento e estorno ocorrem em datas diferentes. Sua combinação pode inflar consumo ou esconder dívida.

**Decisão.** Reconhecer parcelas e estornos categorizados pelo mês de vencimento da fatura e conservar a data original da compra para relatórios. Usar a fatura como compromisso de caixa, com quitação integral manual após o fechamento e transporte de saldo credor por evento vinculado. Preservar os ciclos fechados e registrar estornos em ciclos abertos elegíveis. Manter o saldo vencido na fatura original e registrar estorno de pagamento como contrapartida explícita no livro-caixa.

**Consequências.** Um pagamento reduz caixa e dívida sem repetir a despesa por categoria. O resultado por competência de uma compra parcelada distribui o consumo pelos meses das parcelas. A primeira versão usa dias fixos de ciclo por cartão após o primeiro fato financeiro, com ajuste de fim de mês. Mudanças reais de ciclo e adiantamentos exigem evolução do fluxo. Validar CA-07 a CA-10 e CA-13.

## ADR-005 — Atomicidade, idempotência e processamento em segundo plano

**Contexto.** Reenvio de formulário, concorrência familiar e interrupções durante os trabalhos periódicos podem duplicar operações ou aplicar etapas parciais.

**Decisão.** Agrupar a mutação de negócio, auditoria e registro de idempotência na mesma transação. Usar chave por intenção e restrições de unicidade por fato de negócio. Serializar comandos que dependem de saldo remanescente, crédito aplicado, reservas ou fechamento sobre as raízes afetadas. Executar recorrência e fechamento no processo web por serviço hospedado, com progresso e garantias no PostgreSQL e reprocessamento seguro.

**Consequências.** Reinícios e execução em mais de uma instância podem repetir tentativas, com um único resultado efetivado. Bloqueios e reprocessamento exigem testes de concorrência e ordem estável de aquisição. Uma indisponibilidade do processo posterga o trabalho automático, e a aplicação recupera a janela ao reiniciar e antes de oferecer operações dependentes. Validar CA-04, CA-08 a CA-11, CA-16 e CA-19.

## ADR-006 — Uma base por indicador e projeção determinística

**Contexto.** Dashboard, calendário, relatórios e gráficos podem apresentar totais incompatíveis quando cada tela interpreta datas ou estados por conta própria.

**Decisão.** Usar consultas compartilhadas para caixa, competência e compromissos. Marcar explicitamente a base, o intervalo, o espaço e a seleção de contas. Projetar sobre o saldo registrado até hoje, aplicando compromissos restantes em um horizonte configurável de 90 dias por padrão. Simular atrasados na data de referência, manter a data original no detalhe e informar obrigações sem conta indicada. Produzir séries de gráficos a partir dos totais do servidor.

**Consequências.** A projeção é explicável pelo detalhamento e muda quando o usuário altera compromissos, datas ou realizações. A primeira versão depende dos dados manuais registrados e representa saldo acumulado ao fim de cada dia, com saldo do dia atual atualizado até a hora da consulta. A apuração diária pode ocultar um déficit temporário dentro de um dia. Validar CA-12 a CA-15 e CA-17.

## ADR-007 — Sequência estável e confirmação manual de recorrências

**Contexto.** Alterações no calendário ou execução repetida podem duplicar previsões. Tratar uma cobrança prevista como compra compromete o limite e pode alterar compromissos de uma fatura sem confirmação.

**Decisão.** Identificar a ocorrência por espaço, série e sequência, com regras versionadas por sequência inicial. Gravar cursor e geração juntos sob bloqueio do espaço. Reusar a mesma operação pendente de caixa ao reprogramá-la e preservar edições manuais e confirmações. Em cartão, guardar uma previsão de compra e convertê-la em item de fatura somente com confirmação explícita no fluxo de compras. Na projeção, agrupar estimativas e itens registrados pelo ciclo para apurar um valor previsto por fatura.

**Consequências.** Pausar ou alterar séries afeta a projeção sem alterar o caixa realizado. Após uma indisponibilidade, o processamento recupera lotes com a posição persistida. A projeção explicita quando a recuperação ainda está em andamento. Validar CA-11, CA-13 e CA-14. [Recorrências e projeção de saldo](recorrencias-e-projecao.md)

## ADR-008 — Limites mensais versionados e reservas no saldo livre

**Contexto.** Limites por categoria podem sobrepor limites de subcategorias, e uma saída de caixa pode consumir dinheiro previamente reservado para metas.

**Decisão.** Guardar revisões dos limites por mês e categoria e calcular o orçamento geral por evento de competência. Manter um histórico próprio de reservas por conta e meta. No mesmo bloqueio e transação de postagem, liberar a diferença quando o caixa final da conta ficar abaixo do reservado, priorizando a última alocação alterada.

**Consequências.** O orçamento geral evita dupla contagem e preserva limites históricos. A disponibilidade reflete reservas atuais e uma saída continua registrando o fato financeiro, com liberação vinculada e auditável. Validar CA-05, CA-12 e CA-20. [Orçamentos e metas financeiras](orcamentos-e-metas.md)

## ADR-009 — Projeção de longo prazo e calendário

**Contexto.** Os horizontes de 6 e 12 meses podem ultrapassar a janela de geração de recorrências. O calendário e a projeção precisam aplicar o mesmo tratamento de faturas e pendências.

**Decisão.** Manter o horizonte configurado para materialização e para o resumo do dashboard. Na tela de projeção, complementar a consulta com ocorrências simuladas nos horizontes de 3, 6 e 12 meses, usando regras versionadas e a identidade das sequências existentes. Reusar a consulta de compromissos no calendário. Preservar o vencimento original na agenda e aplicar atrasos no dia de referência apenas no cálculo de saldo.

**Consequências.** Abrir uma projeção longa preserva os lançamentos já materializados. Os filtros de calendário operam sobre a fatura inteira, e o fluxo de caixa mantém uma única obrigação por ciclo. Validar CA-11, CA-13 e CA-14. [Calendário e projeção financeira](calendario-e-projecao.md)

## ADR-010 — Relatórios e exportações com bases explícitas

**Contexto.** Uma análise pode misturar itens de cartão, liquidação de fatura e variação do caixa, produzindo saldos e totais incompatíveis.

**Decisão.** Compor visões de competência e caixa a partir do livro-caixa, dos itens e liquidações de cartão e das previsões compartilhadas. Exportar a mesma leitura por espaço e recorte, sob snapshot consistente e autorização específica. Manter o patrimônio em uma série acumulada de fatos de caixa e dívida. Gravar textos de usuário como texto em XLSX e neutralizar prefixos de fórmula em CSV.

**Consequências.** A mesma competência pode ser conciliada com o dashboard. Uma quitação aparece como saída em caixa e reduz a dívida, enquanto o detalhamento por categoria das compras permanece disponível em competência. A tela e as exportações aplicam limites de período e volume. Validar CA-01 e CA-15. [Critérios e exportações](relatorios-financeiros.md)

## ADR-011 — Convites vinculados ao destinatário e autorização concorrente

**Contexto.** Um link pode circular além do destinatário. Uma mudança de papel pode ocorrer enquanto outra requisição aguarda para gravar no mesmo espaço.

**Decisão.** Vincular o segredo aleatório ao e-mail normalizado confirmado, conservar apenas seu hash e consumir o convite com a associação em uma transação. Transportar o segredo no fragmento HTTPS e aceitar por formulário autenticado com antifalsificação. Usar o bloqueio da linha do espaço para mudanças de acesso e escritas financeiras e reavaliar o papel após a espera. Atribuir ações a identificadores estáveis com exibição por espaço.

**Consequências.** Reemissão, aceite e revogação concorrentes se resolvem sem duplicar associações. Uma sessão aberta perde acesso na requisição seguinte à remoção. Alterações e autoria permanecem disponíveis a quem ainda tem permissão para consulta. Validar CA-01, CA-02 e CA-19. [Espaços compartilhados](espacos-compartilhados.md)

## ADR-012 — Publicação com esquema verificado e restauração paralela

**Contexto.** Os workers e as requisições compartilham o banco. Uma implantação parcial pode permitir escritas de versões incompatíveis.

**Decisão.** Interromper escritores durante a atualização. Aplicar SQL idempotente revisado com um papel de migração e manter a aplicação sem privilégios de DDL. Exigir HTTPS e PostgreSQL VerifyFull em ambientes publicados. A sondagem de prontidão compara a sequência completa das migrations. Recuperar em base nova com conferência de saldos, faturas e vínculos antes de mudar a conexão.

**Consequências.** A operação prevê janela de manutenção e espaço para uma cópia adicional. Uma versão anterior com histórico diferente exige recuperação compatível ou correção progressiva. As sondas orientam o roteamento, sem suspender workers. Operação e evidências de RNF-05 e CA-18 constam no [guia](operacao.md) e no [ensaio](validacao-publicacao.md).

## ADR-013 — Instalação privada com proprietário único

**Contexto.** O proprietário usará o ambiente publicado para finanças pessoais e validação de funcionalidades. Cadastro e convites ampliariam o acesso sem necessidade operacional.

**Decisão.** Exigir em produção e homologação o UUID do Identity em configuração protegida. Validar o identificador na entrada e a cada solicitação autenticada, além das permissões por espaço. Reservar criação e recuperação ao operador local. Compilar o ZIP sem catálogo demonstrativo. Usar um servidor Linux com HTTPS pela rede privada, banco persistente local e backup criptografado em armazenamento independente.

**Consequências.** O modo colaborativo permanece disponível para desenvolvimento e testes. A mudança de proprietário exige intervenção administrativa. O servidor único concentra a indisponibilidade da aplicação e do banco. A restauração externa e a proteção da conta administrativa são essenciais. Ver CA-21 e [publicação privada](publicacao-privada.md).

## ADR-014 — PostgreSQL gerenciado e execução no Render

**Decisão.** Manter o mesmo DbContext, provedor Npgsql e histórico EF Core. Resolver DefaultConnection antes de PostgreSql e converter URLs PostgreSQL em memória com VerifyFull. Separar conexão direta de administração da conexão da aplicação. O processo web nunca migra automaticamente. No Render, usar a porta e o nome público atribuídos pela plataforma, TLS na borda e acesso por UUID do proprietário.

**Consequências.** A opção Render Web Service expõe a página de login na internet. A restrição de rede do Tailscale não é herdada. A persistência das chaves da aplicação, o backup do banco remoto e a execução contínua dos workers precisam ser provisionados separadamente. Ver [procedimento do Neon e Render](neon-render.md).

## ADR-015 — Convites familiares no perfil privado

Habilitar por `PrivateAccess__FamilyInvites=true`. O proprietário copia o link e o entrega ao destinatário em particular. A posse do link de uso único e a correspondência do e-mail autorizam o cadastro e o vínculo em uma transação. O fluxo dispensa entrega SMTP e depende de o proprietário enviar o link à pessoa certa.

Conservar o UUID de administração. Convidados acessam apenas espaços familiares desse proprietário nos quais tenham associação ativa como Editor ou Visualizador. O espaço pessoal, o cadastro público, a recuperação pública e a transferência de propriedade permanecem protegidos. Para voltar ao modo individual, remova a variável e publique novamente. A suspensão preserva as associações no banco. Remova o participante para revogar a associação em definitivo. Ver CA-22.
