# Modelo financeiro e regras de negócio

[Planejamento, requisitos e critérios de aceitação](planejamento.md) · [Decisões arquiteturais](decisoes-arquiteturais.md)

## Conceitos e datas

- **Caixa realizado** é o saldo derivado da soma dos movimentos confirmados até a data de referência, incluindo a abertura. Há saldo por conta e consolidado do conjunto selecionado.
- **Previsão** é um compromisso de caixa em aberto. Uma ocorrência pode conservar valor e data originalmente previstos e, depois da confirmação, registrar valor e data realizados. Somente a parte ainda em aberto contribui para o futuro.
- **Competência** é a data de reconhecimento do resultado econômico na aplicação. Em receitas e despesas diretas o usuário informa a data. Em cartões, cada parcela ou estorno categorizado usa o mês de vencimento da fatura como referência de orçamento e comprometimento. A data original da compra fica disponível para relatórios. No orçamento mensal, parcelas confirmadas já atribuídas ao mês contam para seu consumo, inclusive se a fatura estiver aberta. Compromissos de meses futuros podem ser consultados explicitamente.
- **Disponível para uso** é o caixa realizado menos as reservas ativas. Saldo devedor de cartão e limite de crédito ficam em indicadores próprios. Saldo projetado usa caixa total como base.
- Use armazenagem em BRL com duas casas decimais, `decimal` em C# e `numeric(19,2)` no PostgreSQL. Entradas monetárias com frações de centavo são recusadas antes do mapeamento. Quantias são positivas em comandos de receita, despesa, transferência e pagamento. O tipo determina o sinal dos movimentos. Abertura e ajuste de saldo aceitam diferenças com sinal. Ajustes, transferências e pagamento de fatura são exibidos no fluxo de caixa conforme seu tipo e efeito.
- Use `date` para competência, previsão, vencimento, fechamento e efetivação. Use `timestamptz` e UTC para auditoria e processamento. O espaço usa `America/Sao_Paulo` por padrão, com fuso fixado na criação nesta primeira versão. As janelas mensais são inclusivas no primeiro dia e exclusivas no primeiro dia do mês seguinte. O usuário registra a data efetiva já ocorrida. O calendário usa dias corridos e preserva o vencimento informado em feriados e fins de semana.

## Domínio e limites dos agregados

| Raiz ou conceito | Entidades dependentes e invariantes |
| --- | --- |
| Espaço financeiro | Associações e convites. Exatamente um proprietário ativo controla o compartilhamento. O espaço pessoal tem apenas seu proprietário. Cada comando financeiro pertence a um único espaço. |
| Conta ou carteira | Uma espécie de conta de caixa. Seu saldo é derivado de movimentos. Arquivamento depende de saldo zerado e ausência de reservas, previsões ou vínculo ativo como conta de pagamento. |
| Categoria | Hierarquia de até dois níveis. O tipo de receita ou despesa é comum entre pai e filho. Arquivamento preserva referências históricas e impede novas seleções. |
| Operação financeira | Intenção planejada, realização direta ou correção. É a unidade de confirmação. Seus movimentos de caixa, quando existem, representam os efeitos realizados por conta. Tipo e referências determinam a forma válida da operação. |
| Cartão de crédito | Mantém ciclo, limite e conta sugerida para projeção. A compra confirmada origina parcelas. A fatura reúne itens de um ciclo, pagamentos posteriores e eventuais créditos. |
| Série recorrente | Regra versionada e ocorrências estáveis vinculadas a movimentações pendentes de caixa ou a estimativas de compra em cartão. Uma execução repetida materializa as mesmas ocorrências. |
| Orçamento mensal | Limite de despesa para uma categoria folha ou toda a categoria raiz no mês. Consumo é derivado das despesas pela mesma lógica de competência dos relatórios. |
| Meta financeira | Valor-alvo e reservas virtuais por conta. O saldo reservado deriva de aportes e resgates confirmados. |

```mermaid
erDiagram
    USUARIO ||--o{ ASSOCIACAO : participa
    ESPACO ||--|{ ASSOCIACAO : autoriza
    ESPACO ||--o{ CONVITE : emite
    ESPACO ||--o{ CONTA : contem
    ESPACO ||--o{ CATEGORIA : classifica
    CATEGORIA o|--o{ CATEGORIA : agrupa
    ESPACO ||--o{ OPERACAO : registra
    OPERACAO ||--o{ MOVIMENTO_CAIXA : produz
    CONTA ||--o{ MOVIMENTO_CAIXA : recebe
    ESPACO ||--o{ CARTAO : possui
    CARTAO ||--o{ COMPRA_CARTAO : registra
    CARTAO ||--o{ FATURA : fecha
    COMPRA_CARTAO o|--o{ ITEM_FATURA : origina
    FATURA ||--o{ ITEM_FATURA : agrega
    FATURA ||--o{ PAGAMENTO_FATURA : recebe
    OPERACAO ||--o| PAGAMENTO_FATURA : confirma
    ESPACO ||--o{ SERIE_RECORRENTE : define
    SERIE_RECORRENTE ||--o{ OCORRENCIA : gera
    OCORRENCIA ||--|| OPERACAO : referencia
    CATEGORIA ||--o{ ORCAMENTO : delimita
    ESPACO ||--o{ META : define
    META ||--o{ MOVIMENTO_RESERVA : acumula
    CONTA ||--o{ MOVIMENTO_RESERVA : vincula
```

## Modelo relacional lógico

Usar `uuid` para identificadores financeiros. Nas tabelas pertencentes ao espaço, usar chave `(espaco_id, id)` ou chave natural composta que comece em `espaco_id`. Referências para recursos financeiros sempre repetem o espaço na chave estrangeira. A identidade do usuário é global e segue o tipo configurado no Identity. Índices únicos abaixo incluem o espaço quando aplicável. O diagrama mostra os vínculos principais; a tabela especifica também relações auxiliares e restrições.

| Tabela | Campos e referências principais | Restrições e índices essenciais |
| --- | --- | --- |
| `usuario` | Entidade do Identity, e-mail normalizado, estado de confirmação. | E-mail normalizado único para identificar o destinatário do convite. |
| `espaco_financeiro` | ID, nome, tipo pessoal/familiar, usuário titular para o espaço pessoal, moeda, fuso, datas e estado. | Um espaço pessoal por usuário. Moeda BRL. |
| `associacao` | Espaço, usuário, papel proprietário/editor/leitor, estado e datas. | Chave natural `(espaco_id, usuario_id)`. Índice único parcial de proprietário ativo por espaço e índice por usuário ativo para o seletor. |
| `convite` | Espaço, e-mail normalizado, papel, resumo criptográfico do token, vencimento, estado, emissor/aceitante. | Token único; convite pendente único por espaço/e-mail. Emissão revoga ou expira o convite anterior na mesma transação. |
| `conta` | Espaço, nome, tipo, estado ativo/arquivado. | Abertura é uma operação. Arquivamento mantém os vínculos. |
| `categoria` | Espaço, nome, natureza receita/despesa, categoria pai opcional, estado. | Pai no mesmo espaço e de mesma natureza, sem ciclos e com um único nível de subcategoria. O vínculo ao pai permanece estável depois do primeiro uso financeiro. |
| `operacao` | Espaço, tipo, estado prevista/realizada/cancelada, contas de origem/destino conforme tipo, categoria, descrição ou justificativa, competência, data e valor previstos originais, data e valor previstos vigentes, data e valor efetivos, tarifas previstas e efetiva quando aplicáveis, vínculo e tipo de relação com a operação original, autor. | Campos obrigatórios por tipo e estado; origem e destino distintos em transferências; abertura única por conta, inclusive quando zerada; uma inversão corretiva por operação original. Índices por estado/data prevista e por competência/categoria. |
| `movimento_caixa` | Espaço, operação, conta, componente, valor assinado, data efetiva. | Único por operação/componente previsto pela regra; valor diferente de zero, sem atualização direta. Índice por conta/data efetiva. |
| `cartao` | Espaço, nome, últimos quatro dígitos opcionais, limite, dias de fechamento e vencimento, conta sugerida opcional, estado. | Dias de 1 a 31, limite positivo e vínculo a conta ativa do mesmo espaço para novas atribuições. |
| `compra_cartao` | Espaço, cartão, categoria de despesa, data original, descrição, total, número de parcelas e autor. | Total positivo e número de parcelas entre 1 e a quantidade de centavos do total. Parcelas em ciclos consecutivos. |
| `fatura` | Espaço, cartão, início e fim do ciclo, vencimento, estado aberto/fechado, conta sugerida opcional, total fechado e instante de fechamento. | Única por cartão/data de fechamento. Vencimento posterior ao fechamento. Itens e total fechados ficam congelados. Índice por vencimento no espaço. |
| `item_fatura` | Espaço, fatura, tipo parcela/estorno/encargo/crédito transportado, valor assinado, categoria para itens de consumo, compra e número da parcela quando aplicáveis, data original do evento para estornos e encargos, item de origem do estorno ou fatura de origem do crédito, estado ativo/cancelado. | Um item de parcela por compra/número; um transporte por fatura de origem. Validar cartão e espaço nas origens e destinos. Cancelamento de parcela mantém registro e exige fatura aberta. |
| `pagamento_fatura` | Espaço, fatura, operação de caixa, valor e referência ao pagamento original quando for inversão. | Cada pagamento tem operação única; uma inversão por original; saldo devedor validado sob bloqueio da fatura/cartão. |
| `serie_recorrente` e `versao_serie` | Série, frequência, sequência efetiva, data âncora, modelo de receita ou despesa, conta ou cartão, categoria, valor, término opcional e cursor persistido. | Versão vigente única por série e sequência inicial. Índice por espaço e próxima data para geração em lotes. |
| `ocorrencia_recorrente` | Espaço, série, sequência, versão da regra, data programada, data e valor previstos, vínculo com operação ou compra e marca de exceção manual. | Única por espaço, série e sequência. Cada operação ou compra pode pertencer a uma única ocorrência. Ao pular uma previsão em conta, a operação cancelada fica no histórico. |
| `orcamento` | Espaço, primeiro dia do mês, categoria opcional, limite, versão e autor. | Revisão única por espaço, mês e categoria, incluindo o orçamento geral sem categoria. Limite positivo e categoria de despesa. |
| `meta` | Espaço, nome, descrição, valor-alvo, data-alvo opcional, prioridade, versão e estado. | Valor-alvo positivo. Meta arquivada requer reserva zerada. |
| `movimento_reserva` | Espaço, meta, conta, operação de origem quando causada por ajuste de disponibilidade, data, tipo aporte/resgate, valor assinado e ator. | Valor diferente de zero. O total por meta e conta fica sempre a partir de zero. O total por conta cabe no maior valor entre zero e o saldo atual da conta. Índice por conta e meta; origem automática única por operação e alocação. |
| `registro_idempotencia` | Espaço, ator, tipo de comando, chave, hash da entrada normalizada, recurso e resultado efetivado ou referência. | Único por `(espaco_id, ator_id, tipo_comando, chave)`. Registro e alteração de negócio usam a mesma transação. |
| `evento_auditoria` | Espaço, ator ou serviço, tipo, recurso, vínculo de correlação e instante UTC. | Registro acrescentado junto à mutação efetivada. Índices por espaço/data e espaço/recurso. |

Aplicar `NOT NULL`, `CHECK`, chaves estrangeiras e índices únicos às invariantes de linha e identidade. Validar invariantes entre linhas em operações de domínio transacionais, com bloqueio na raiz correspondente ou acesso concorrente serializado. Use exclusão restrita nas referências históricas. Use índices adicionais só quando os planos das consultas indicarem necessidade. Relatórios, dashboard, calendário e projeção são consultas derivadas.

## Regras financeiras

### RFN-01 — Acesso a espaços

O proprietário tem acesso financeiro e administra o nome do espaço, associações, convites e histórico. O editor grava e consulta dados financeiros. O visualizador consulta dados e pode exportá-los. O servidor valida a associação ativa a cada solicitação com base no espaço solicitado e recarrega o recurso dentro daquele espaço. A rota define o espaço de trabalho. Preferências e IDs enviados pelo cliente têm finalidade de seleção. Escritas financeiras e mudanças de acesso bloqueiam a linha do espaço e reavaliam a permissão após o bloqueio. O espaço pessoal tem uma única associação e segue privado. Convites familiares são de uso único, expiram em sete dias e exigem e-mail confirmado do destinatário. Aceitar associação e consumir convite são efeitos atômicos. [Espaços compartilhados](espacos-compartilhados.md)

### RFN-02 — Abertura, caixa, competência e correção

A abertura tem data efetiva e valor com sinal, incluindo abertura zerada, gravada como operação sem movimento. A conta começa a movimentar nessa data. O extrato aplica a data de efetivação e distingue abertura, ajuste e correção. Abertura e ajuste de conciliação ficam fora do resultado por categoria. Para corrigir abertura depois do cadastro, registre ajuste com justificativa. Uma receita ou despesa direta em estado realizado contribui ao caixa pela data efetiva e ao resultado pela competência informada. Uma previsão cancelada continua no histórico e sai dos compromissos.

A realização de uma previsão ocorre uma vez, em sua totalidade, com valor efetivo informado. Se parte do compromisso permanecer pendente, mantenha uma previsão distinta para o restante. A realização pode conservar a categoria arquivada que já constava da previsão. Para mudar a classificação, selecione uma categoria ativa. Corrigir valor, conta, categoria ou data de operação realizada registra uma inversão vinculada e, quando aplicável, uma operação substituta na mesma transação. A correção de erro de registro usa a data efetiva e a competência originais para anular a versão incorreta; a substituta usa os dados corretos. Uma devolução real é um evento posterior, total ou parcial, vinculado ao original, com a data factual e a mesma categoria econômica. A soma das devoluções vigentes fica limitada ao valor da operação de origem, sob bloqueio. Uma substituição do original preserva o vínculo com as devoluções da mesma operação e deve respeitar o limite remanescente; inverter uma devolução incorreta libera esse limite. Relatórios históricos podem mudar com registros retroativos; a auditoria guarda o instante do registro. Pagamento de fatura e operações de cartão seguem as regras próprias abaixo.

### RFN-03 — Transferências, saldo negativo e arquivamento

Origem e destino são contas ativas e distintas do mesmo espaço. Confirmação gera duas pernas simultâneas, com principal igual e sinais opostos, na mesma data efetiva. Uma tarifa informada usa uma terceira perna de saída na origem e conta como despesa na categoria de tarifa. O orçamento e o relatório por competência incluem a tarifa uma vez. Correções produzem o reverso completo das pernas. O fluxo de caixa por conta mostra entradas e saídas integrais; o consolidado elimina as pernas de principal somente quando ambas as contas pertencem ao conjunto da consulta. Parte do conjunto pode corresponder a uma conta selecionada, caso em que a perna aparece como fluxo interno do espaço.

É possível registrar saldo negativo, com indicação na interface. O sistema representa o fato informado mesmo quando ele reduz o espaço para reservas. O arquivamento exige saldo zero, nenhuma reserva, nenhuma previsão pendente e nenhuma atribuição ativa de pagamento do cartão ou fatura. Ocorrências futuras de séries ativas também devem ser remanejadas ou encerradas, inclusive as que estão além da janela de materialização. Históricos permanecem disponíveis; uma alteração retroativa que movimente conta arquivada exige reativação prévia.

### RFN-04 — Compras, parcelamento e ciclo

Uma compra elegível é confirmada manualmente com seu total e sua data original. O sistema divide o valor em centavos inteiros, distribui os centavos excedentes a partir da primeira parcela e valida a soma. Uma compra de R$ 100,00 em três parcelas resulta em R$ 33,34, R$ 33,33 e R$ 33,33. A primeira entra no primeiro ciclo aberto com fechamento igual ou posterior à data da compra, e as demais seguem os ciclos mensais consecutivos. Os dias de fechamento e vencimento ficam fixos para um cartão após seu primeiro fato financeiro. Cada ciclo começa no dia seguinte ao fechamento anterior e inclui o dia do próprio fechamento. Um dia que excede o tamanho do mês é ajustado ao último dia daquele mês. O vencimento usa o primeiro dia configurado, com o mesmo ajuste, estritamente posterior ao fechamento.

Ao começar o dia seguinte ao fechamento no fuso do espaço, o ciclo fica inelegível para novos itens e deve ser fechado antes de escritas que dependam dele. Uma compra informada com atraso permanece com a data original e entra no primeiro ciclo elegível. O consumo de cartão é atribuído ao mês de vencimento de cada parcela ou estorno categorizado. A exposição de crédito estimada soma o saldo devedor vigente das faturas fechadas e os valores assinados dos itens ativos de todos os ciclos abertos, inclusive parcelas futuras e créditos já transportados para esses ciclos. Cada crédito participa pela sua ocorrência no ciclo aberto. O limite é informativo e pode ficar excedido. Se a posição líquida for credora, mostre crédito disponível separadamente.

### RFN-05 — Fechamento, pagamento, atraso e estorno de cartão

Feche ciclos por cartão em ordem cronológica, preservando os itens ativos e o total assinado. O saldo a pagar corresponde a `max(0, total da fatura − pagamentos vigentes)`. A situação de pagamento e atraso deriva do saldo remanescente e do vencimento, independentemente do estado de fechamento. Um saldo vencido continua na fatura original. O fluxo inicial registra a quitação integral e o estorno do pagamento. Pagamento mínimo, rotativo e renegociação ficam fora desse fluxo. A baixa é um registro manual após o fechamento, com valor positivo, data efetiva a partir do fechamento e no máximo hoje, e conta efetivamente usada. Guarde a conta de pagamento prevista na fatura, inicialmente sugerida pelo cartão. Alterar essa sugestão no cartão vale para faturas criadas em seguida; faturas existentes permitem ajustar sua conta prevista sem alterar os itens fechados ou a conta de pagamentos efetuados. A fatura aceita um pagamento integral vigente. Adiantamentos de faturas abertas e pagamentos excedentes ficam fora do fluxo. A inversão de um pagamento já efetuado registra o movimento contrário, reduz os pagamentos vigentes e pode reabrir a obrigação, preservando o estado fechado dos itens. A data distingue correção retroativa de uma devolução efetiva.

Uma fatura fechada com total negativo transfere o crédito integral uma única vez para a fatura imediatamente seguinte no mesmo cartão, com referência à origem. Esse transporte é saldo credor interno e participa da obrigação de caixa, sem efeito em consumo por categoria. Um estorno de compra, parcial ou total, gera item negativo na próxima fatura aberta elegível, com a categoria herdada e referência a cada parcela que originou o estorno. A soma dos estornos de uma parcela fica limitada ao valor dessa parcela. Se o emissor cancelar uma parcela por inteiro antes do fechamento, o usuário pode cancelar seu item em aberto, desde que ainda não haja estorno vinculado. A mesma parcela cancelada fica inelegível para estorno. Parcelas em faturas fechadas são corrigidas por crédito em ciclo posterior. O arquivamento de cartão exige ausência de dívida, parcelas em aberto e crédito líquido a transportar ou usar.

### RFN-06 — Recorrência

Uma série de receita, despesa ou assinatura materializa previsões em conta ou cartão. Ela começa na data âncora e aceita data final inclusiva ou limite de ocorrências. São aceitos períodos semanais, quinzenais, mensais, bimestrais, trimestrais, semestrais, anuais e intervalos em dias ou meses. Após ajuste para um mês mais curto, o próximo retorno ao dia da âncora depende do calendário. A sequência identifica cada ocorrência mesmo quando uma versão futura muda data ou frequência. A edição a partir de uma ocorrência futura atualiza ou suspende as previsões automáticas e preserva confirmações, cancelamentos individuais e exceções manuais. Pausa e encerramento alcançam a programação a partir do corte. Reativar recupera os compromissos nas datas programadas durante a pausa.

Materializar pendências no fuso do espaço com horizonte configurável de 90 dias por padrão. Processar atrasos em lotes limitados e retomar da posição persistida. Sinalizar na projeção quando a janela ainda estiver incompleta. Em conta, a confirmação exige data e valor efetivos. Em cartão, a confirmação registra uma compra à vista vinculada à ocorrência no ciclo aberto elegível. A previsão de cartão compõe a fatura estimada até a confirmação e sai do cálculo no momento em que a compra é registrada. A quitação da fatura continua sendo registrada separadamente. [Regras e operação do módulo](recorrencias-e-projecao.md)

### RFN-07 — Orçamentos e metas

Orçamento de categoria raiz soma seu consumo próprio e o das subcategorias. O orçamento geral usa cada evento de despesa uma vez, inclusive quando raiz e filha têm limites próprios. O realizado por competência é a soma líquida de despesas confirmadas, tarifas, parcelas e encargos do mês, menos estornos e devoluções atribuídos ao mês. O projetado adiciona despesas diretas e tarifas pendentes pela competência prevista e compras recorrentes estimadas pelo vencimento da fatura. O pagamento da fatura aparece no fluxo de caixa. Cada edição de limite cria uma revisão. Replicar o mês anterior preenche apenas os limites ausentes do mês de destino.

A meta usa reservas virtuais em contas, por meio de aporte e resgate. Aporte exige saldo disponível suficiente na conta. Resgate exige reserva suficiente daquela meta e conta. A reserva altera disponibilidade e progresso e preserva o saldo de caixa. Se um fato efetivo reduzir o saldo da conta abaixo do total reservado, libere a diferença na mesma transação, da reserva da meta alterada mais recentemente à mais antiga, com o ID da meta como desempate estável. Registre cada liberação e indique a meta afetada. Uma correção de caixa que aumente o saldo devolve disponibilidade, e a reposição da meta é um novo aporte explicitamente confirmado pelo usuário.

### RFN-08 — Calendário, projeção e relatórios

Calcule a projeção a partir do saldo realizado registrado até hoje, no fuso do espaço. Aplique os compromissos em aberto sobre esse saldo, por dia. Use a data prevista vigente de receitas, despesas e transferências e o vencimento da fatura para cartão. Traga uma obrigação ou previsão vencida para hoje no cálculo, com a data original e a marca de atraso na lista. Uma fatura fechada contribui pelo saldo a pagar. Uma fatura futura ainda aberta contribui pelo total líquido estimado após créditos, limitado a zero quando credora. Para transportar crédito previsto entre ciclos abertos, simule os ciclos em ordem; créditos já transportados como item entram uma vez. Uma quitação já efetuada entra no saldo base e retira a fatura da projeção enquanto o pagamento estiver ativo. Mostre o primeiro dia negativo e os valores que o compõem.

O calendário mostra a obrigação de fatura no vencimento e detalha parcelas na própria fatura. As ocorrências de caixa previstas são listadas pela data prevista e as realizadas pela data efetiva. No consolidado de todas as contas, inclua faturas sem conta indicada. Na projeção de uma conta ou de um subconjunto, use a conta de pagamento indicada para cada fatura e mostre compromissos sem conta à parte. Use a melhor estimativa corrente também para séries pendentes. Na falta de dado futuro informado, a projeção reflete apenas compromissos registrados ou programados.

A consulta de projeção oferece horizontes de 3, 6 e 12 meses e apresenta o saldo previsto por dia ou mês. O comprometimento mensal divide as saídas previstas no período pela receita prevista, com os atrasados separados. Atrasos conservam o vencimento original no calendário e repercutem no caixa projetado de hoje. Além da janela de geração, séries vigentes são simuladas na consulta por sequência e revisão. [Calendário e projeção financeira](calendario-e-projecao.md)

Fluxo de caixa, resultado por competência e posição patrimonial têm filtros e bases explícitos. O detalhamento, as tabelas, os gráficos, o dashboard e as exportações reutilizam as consultas financeiras por base, espaço e critérios de seleção. O extrato inclui abertura e ajustes identificados e permite conferir o saldo final como saldo inicial do intervalo mais movimentos no intervalo. O CSV usa UTF-8, cabeçalhos em português e vírgula decimal. O Excel usa células numéricas formatadas em BRL e texto literal para campos livres. Os dois formatos protegem textos de usuários contra interpretação como fórmulas. [Relatórios financeiros](relatorios-financeiros.md)

No dashboard, o mês selecionado orienta o resultado por competência e a evolução do caixa pela data efetiva. A posição atual, os vencimentos e a projeção usam o dia de referência do espaço. O comprometimento previsto representa saídas, incluindo obrigações líquidas de faturas e tarifas. Recebimentos previstos afetam o saldo projetado. [Critérios dos indicadores](dashboard-financeiro.md)

### RFN-09 — Atomicidade, rastreamento e duplicidade

Todo comando financeiro mutável registra uma chave gerada para a intenção do usuário. O servidor normaliza o conteúdo relevante e associa o resultado ao ator, espaço, tipo e chave. Em repetição idêntica, devolve a operação existente após validar o acesso atual. Em conteúdo diferente, devolve conflito e preserva o resultado anterior. A chave acompanha o recurso enquanto a operação estiver retida. Use restrições de negócio independentes do token para abertura, ocorrência recorrente, parcela, fechamento, transporte de crédito e reversão. Para lançamentos manuais semelhantes, compare tipo, conta ou cartão, data e valor, indique a semelhança e permita confirmação explícita. Lançamentos legítimos podem compartilhar os mesmos atributos.

Transfira, efetive, feche, pague, estorne e corrija na fronteira transacional do respectivo caso de uso, incluindo auditoria, caixa e futuras obrigações quando afetados. Bloqueie as raízes que guardam invariantes de soma, com uma ordem total de aquisição documentada na implementação. Em laços de trabalho e conflitos recuperáveis, repita o comando completo com a mesma chave e releia o estado. Índices únicos dão a proteção final contra a corrida de criação. Consultas com totais relacionados usam a mesma visão de dados para evitar leituras de estados intermediários.

## Análise crítica de inconsistências

| Risco | Como surge | Regra e verificação |
| --- | --- | --- |
| Despesa duplicada no cartão | Somar parcelas ao pagamento da fatura na mesma base ou projetar os dois como caixa. | Parcelas e estornos entram na competência. Pagamentos entram no caixa. Projeção aplica o saldo da fatura uma vez. CA-07, CA-08 e CA-13. |
| Patrimônio muda por transferência | Registrar duas transações independentes ou eliminar uma perna em relatório por conta. | Transação única; consolidado elimina apenas o par incluído. A tarifa permanece separada. CA-04 e CA-14. |
| Centavos desaparecem | Dividir parcelas com arredondamento independente. | Distribuir o resto em centavos de forma determinística e validar a soma. CA-07. |
| Fechamento muda depois do pagamento | Alterar fatura fechada retroativamente ou consumir um crédito duas vezes. | Congelar itens e total, creditar em ciclo elegível e transportar crédito uma vez com vínculo de origem. CA-09 e CA-10. |
| Quitação indevida ou dívida esquecida | Dois pagamentos leem o mesmo saldo, ou a dívida vencida é somada também à fatura seguinte. | Recalcular sob bloqueio, manter dívida e pagamento vinculados à fatura original; em atraso, alterar somente a data simulada de saída. CA-08, CA-09 e CA-13. |
| Previsão reaparece após realização ou cancelamento | Tarefa recorrente repete uma ocorrência, ou o relatório inclui compromisso já baixado. | Uma chave por ocorrência; distinguir calendário, histórico e compromissos em aberto. CA-03 e CA-11. |
| Orçamento ou meta distorce o caixa | Misturar competência e caixa, repetir categoria filha, tratar reserva como retirada ou deixar uma reserva maior que o caixa após uma saída. | Aplicar a base explícita, agregar eventos únicos e manter reservas virtuais auditadas. CA-12, CA-15 e CA-20. |
| Ajuste mascara divergência de registro | Usar ajuste de saldo para corrigir compra, pagamento ou transferência específica. | Exibir ajuste como evento identificado e auditado, com justificativa. Quando a origem é conhecida, o fluxo de correção atua sobre a operação vinculada. CA-03, CA-06 e CA-19. |
| Saldos se tornam visíveis em outro espaço | Busca por ID, relacionamento indireto ou CSV deixa escapar o filtro de espaço. | Combinar autorização por associação, escopo de consulta e chaves estrangeiras compostas; testar acesso direto, reassociação de IDs e revogação. CA-01 e CA-02. |
| Projeção transmite certeza indevida | Datas previstas atrasam, despesas podem faltar e faturas manuais podem divergir do emissor. | Exibir origem, atraso e data de referência. A cobrança manual depende da conferência do usuário. Compromissos sem conta continuam visíveis. CA-13 e CA-14. |
