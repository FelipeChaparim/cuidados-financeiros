# Dashboard financeiro

O dashboard é a página **Visão geral** de cada espaço em `/espacos/{spaceId}`. O seletor **Período de análise** aceita um mês até o atual e guarda a seleção em `?periodo=AAAA-MM`. Ele altera resultado, evolução do caixa e últimas movimentações. A posição de hoje e os próximos vencimentos sempre usam a data atual no fuso do espaço.

| Indicador | Base |
| --- | --- |
| Saldo total disponível | Caixa realizado até hoje, incluindo abertura e ajustes, menos as reservas de metas. |
| Saldo previsto | Caixa realizado mais os compromissos de entrada e saída em aberto até o fim do horizonte de projeção. Atrasados entram na estimativa de hoje. |
| Receitas e despesas mensais | Valores líquidos por competência. Receitas, despesas diretas e tarifas confirmadas usam a competência registrada. Compras e estornos de cartão usam o mês de vencimento da fatura. |
| Resultado e taxa de economia | Receitas líquidas menos despesas líquidas. A taxa divide o resultado pelas receitas líquidas quando elas são positivas. |
| Contas pendentes e atrasadas | Quantidade de despesas e transferências com tarifa pendentes, em qualquer data. Atrasadas são o subconjunto com vencimento anterior a hoje. |
| Faturas em aberto | Faturas registradas com saldo positivo e sem pagamento integral ativo, incluindo as fechadas que ainda estão a pagar. |
| Limites disponíveis | Soma dos limites disponíveis de cada cartão segundo o módulo de cartões. |
| Comprometimento futuro | Saídas previstas no horizonte de projeção. Soma despesas diretas, tarifas e faturas estimadas líquidas de créditos. O principal de transferências internas é excluído. |

O resultado usa lançamentos realizados e compras confirmadas. Abertura, ajustes e pagamentos de fatura afetam o caixa. O principal de transferências se anula no caixa consolidado e fica fora do resultado. Estornos diretos usam os sinais do livro-caixa e a competência da operação de estorno. Despesas de subcategorias entram uma vez na respectiva categoria principal. Uma correção segue a data de competência de cada operação efetivada no motor de movimentações.

A evolução mensal mostra até seis meses até o selecionado. A evolução de saldo usa o fechamento de cada dia, com saldo de abertura do período. O gráfico de comprometimento inclui os meses cobertos pelo horizonte, que pode terminar no decorrer do último mês. Os gráficos em Chart.js têm os mesmos valores disponíveis em tabelas. Em categorias, quando há mais de oito valores, o gráfico mostra as sete maiores variações absolutas e agrupa o restante.

## Consultas e verificação

O dashboard verifica a associação ativa e reúne as leituras em uma transação PostgreSQL de leitura repetível. Usa as posições dos serviços de contas e cartões, a consulta de movimentações e o mesmo cálculo da página de projeção. A consulta de competência agrega os valores no banco por mês e categoria. A evolução de caixa agrupa por dia, incluindo o saldo anterior ao período. As listas de vencimentos e movimentações recentes têm até sete itens. Os dados monetários permanecem em `decimal` até a apresentação.

O dashboard tenta recuperar um lote de recorrências antes da leitura e sinaliza uma projeção parcial quando ainda há previsões a processar. As permissões determinam se os atalhos de lançamento aparecem.

O resumo de orçamentos acompanha o mês selecionado. O resumo de metas mostra reservas atuais por prioridade, com acesso aos detalhes. [Orçamentos e metas financeiras](orcamentos-e-metas.md)

Os testes de integração com PostgreSQL verificam a conciliação entre caixa e competência, a ausência de dupla contagem de faturas e transferências, a projeção com recorrências, os estornos, a seleção de período e o isolamento entre espaços.
