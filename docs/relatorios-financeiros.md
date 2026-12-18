# Relatórios financeiros

Abra **Relatórios** no menu do espaço financeiro. A tela padrão apresenta o mês atual e os onze anteriores por competência. Os filtros incluem datas inicial e final, conta, cartão, categoria ou subcategoria, situação, tipo de movimento e regime. Selecionar uma categoria principal inclui as suas subcategorias. O intervalo inclui as duas datas. Comparativos podem conter meses ou anos parciais.

## Critérios de contabilização

| Seção | Critério |
| --- | --- |
| Competência | Data de competência para movimentos em conta. Vencimento da fatura para parcelas e estornos de cartão já registrados. O pagamento e seu estorno pertencem ao caixa. |
| Caixa | Data de efetivação para movimentos realizados. A fatura paga aparece como saída líquida do cartão e da conta pagadora. O estorno do pagamento inverte a saída. O filtro de categoria aplica-se a itens categorizados. Para analisar categorias de compras em cartão, selecione competência. |
| Transferências e ajustes | O principal das transferências, as aberturas e os ajustes compõem a variação de caixa. Receitas e despesas incluem apenas movimentos classificados, com a tarifa de transferência tratada como despesa. O saldo de um recorte por conta pode refletir apenas uma perna da transferência. |
| Planejado versus realizado | O previsto inclui os compromissos em aberto nas datas do relatório e, com todas as situações, previsões preservadas na confirmação e vencimentos originais de faturas quitadas ativas. Em caixa, faturas em aberto usam o valor líquido da projeção por ciclo. Em competência, cobranças recorrentes em cartão aguardando confirmação ficam no previsto. Parcelas já registradas ficam no realizado por competência, inclusive nos meses futuros. Recorrências além da janela de materialização são simuladas por até 12 meses a partir da data de referência. |
| Limite de orçamento | Última revisão do limite mensal geral, ou do limite da categoria selecionada, em competência com todas as contas, cartões, situações e tipos. Um mês parcial exibe o limite mensal integral. |
| Dimensões de despesa | Categoria principal, subcategoria, conta, cartão, periodicidade e essencialidade. Compras por competência usam a conta pagadora da fatura quitada ou a conta de pagamento indicada na fatura em aberto. Despesas vinculadas a recorrências são fixas e as demais despesas classificáveis são variáveis. A essencialidade configurada na subcategoria prevalece sobre a classificação da categoria principal. |
| Indicadores | Resultado é a receita líquida menos a despesa líquida. Comprometimento divide a despesa líquida realizada pela receita líquida realizada. Taxa de economia divide o resultado pela receita líquida realizada. Ambos os percentuais exigem receita positiva. |
| Patrimônio financeiro | Caixa realizado menos dívida líquida de cartão, inclusive parcelas remanescentes de compras já registradas. Usa a posição até o fim de cada mês ou a última data observada no recorte, o que ocorrer primeiro. Quitações e seus estornos afetam caixa e dívida na data efetiva. Esta seção aplica os filtros de conta e cartão. |
| Parcelamentos | Vencimento de cada parcela, data da compra, valor, número da parcela e situação de quitação. A janela usa o vencimento mesmo com o regime de caixa selecionado. |

## Exportação

- O CSV exporta a tabela selecionada no formulário. Usa UTF-8 com BOM, ponto e vírgula, datas em `dd/MM/aaaa` e vírgula decimal. Aspas são escapadas e textos com prefixos interpretáveis como fórmulas são neutralizados.
- O Excel inclui critérios, lançamentos, comparativo mensal, comparativo anual, despesas por dimensão, patrimônio e parcelamentos. Valores financeiros usam formatação BRL. Valores com mais de 13 dígitos inteiros são gravados como texto para preservar os centavos. [Limites de precisão do Excel](https://support.microsoft.com/pt-br/excel/excel-specifications-and-limits)
- A lista e as exportações usam a mesma consulta e o mesmo recorte. A exportação inclui todos os registros elegíveis, inclusive os que ocupam outras páginas da tabela.
- Proprietário, editor e leitor podem exportar dados dos espaços em que têm associação ativa. A autorização é reavaliada a cada pedido e as referências de conta, cartão e categoria são validadas no espaço.
- O intervalo aceita até 1.827 dias inclusivos. Detalhamentos que ultrapassem 75 mil registros exigem redução do intervalo ou filtros adicionais.

## Implementação e conferência

`FinancialReportQueries` lê dados com snapshot consistente do PostgreSQL. Reusa o livro-caixa de competência, os itens e as liquidações de cartão, os compromissos da projeção e os limites do orçamento. Consultas projetam colunas necessárias e aplicam espaço, período e dimensões no banco. Posições históricas são agregadas no banco antes da composição mensal. A aplicação agrega com `decimal` e entrega ao Chart.js as séries já calculadas. O detalhamento na tela tem paginação de 25 linhas.

As dimensões que dependem de conta, cartão ou categoria agrupam pelo identificador. Se o nome cadastrado coincidir com um rótulo automático, o relatório distingue ambos na tela e nas exportações.

A conferência automatizada usa uma compra de R$ 300 em duas parcelas, receita de R$ 500 com datas diferentes de competência e caixa, tarifa de R$ 5, despesa prevista de R$ 35 realizada por R$ 20 e recorrência pendente de R$ 40. A competência de fevereiro reconhece R$ 500 de receitas e R$ 175 de despesas, em acordo com o dashboard. O caixa reconhece a fatura de R$ 150 uma única vez. Os testes também verificam exportações filtradas, texto semelhante a fórmula e revogação de permissões.
