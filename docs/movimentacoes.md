# Movimentações financeiras

No espaço autenticado, **Movimentações** reúne receitas, despesas, transferências, ajustes e estornos. A lista permite buscar por descrição ou observações, filtrar por tipo, situação, conta, categoria e período, ordenar e paginar. A pesquisa por uma conta inclui transferências em que ela é origem ou destino. O período da lista usa a data efetiva para realizados, o vencimento para pendentes e cancelados e a competência como alternativa. O extrato de **Contas e carteiras** apresenta somente os componentes realizados daquela conta e a abertura.

## Fluxos e efeitos

| Ação | Efeito |
| --- | --- |
| Cadastrar uma receita ou despesa pendente | Guarda a previsão original e os dados vigentes. Nenhum movimento entra no saldo. |
| Confirmar pagamento, recebimento ou transferência | Efetiva a pendência uma única vez. Aceita o valor efetivo e uma data entre a abertura das contas e hoje. Preserva a previsão original. |
| Cancelar uma pendência | Mantém o histórico com situação cancelada. A operação deixa de poder ser realizada. |
| Registrar diretamente como realizada | Receita aumenta o caixa, despesa reduz e ajuste aplica a diferença com sinal e justificativa. |
| Realizar uma transferência | Gera débito e crédito do mesmo principal no mesmo commit. A tarifa, quando informada, gera uma saída adicional com categoria de despesa própria. |
| Editar uma pendência | Guarda a versão anterior, preserva a previsão original e atualiza os dados ainda pendentes. |
| Corrigir uma realização | Cria estorno na data original e um substituto na mesma transação. O registro original permanece no histórico com os vínculos. |
| Estornar uma realização | Registra a contrapartida na data informada, com justificativa. Receitas e despesas admitem estornos parciais até o limite remanescente. Transferências e ajustes são invertidos integralmente. |

Estornos de receitas e despesas permanecem vinculados quando a operação é corrigida. Com estornos vigentes, a correção mantém tipo, conta e categoria e cobre todo o valor já estornado. Inverter um estorno factual restaura o limite uma vez. O valor da operação é lançado em BRL com duas casas decimais no máximo. Categoria principal e subcategoria são apresentadas em conjunto, e o registro guarda a classificação selecionada.

## Persistência e proteção

O motor usa as tabelas `operacao` e `movimento_caixa` da fase anterior. A migration `FinancialMovementEngine` preserva aberturas, ajustes e saldos existentes. Acrescenta estado, datas, classificação, destino, vínculos e previsão original às operações, além das tabelas `comando_caixa` e `revisao_caixa`. A projeção dos sinais, das pernas e da inversão fica em `CashPosting`, no domínio.

Os comandos bloqueiam a linha do espaço e conferem novamente a associação ativa antes de gravar. Operações, movimentos, revisões, comprovantes de idempotência e auditoria são persistidos na mesma transação. A chave de envio identifica uma intenção por ator e espaço. Reenviar o mesmo conteúdo devolve o resultado inicial, enquanto dados incompatíveis retornam conflito. Confirmação, edição e cancelamento de pendências validam a versão. Cadastros semelhantes com outra chave pedem confirmação explícita.

Contas com pendências devem ser regularizadas antes do arquivamento. Categorias usadas conservam o tipo e a posição na hierarquia, e previsões já classificadas podem ser confirmadas depois de a categoria ser arquivada. O [módulo de cartões](cartoes-e-faturas.md) usa o livro-caixa para quitações e estornos de pagamento. Relatórios por competência e lançamentos recorrentes seguem o [planejamento](planejamento.md).
