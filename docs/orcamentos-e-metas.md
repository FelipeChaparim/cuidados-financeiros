# Orçamentos e metas financeiras

## Orçamentos

Em **Planejamento → Orçamentos**, escolha o mês e defina o limite geral ou limites por categoria de despesa e subcategoria. O limite geral considera cada despesa uma vez. O limite da categoria principal inclui suas subcategorias. Um limite de subcategoria controla somente aquela subcategoria.

| Indicador | Cálculo |
| --- | --- |
| Consumido | Despesas líquidas, tarifas realizadas e parcelas e estornos de cartão confirmados pela competência do período. |
| Comprometido | Despesas e tarifas pendentes pela competência, incluindo recorrências de caixa. Estimativas de recorrências em cartão usam o vencimento do ciclo previsto. |
| Restante realizado | Limite menos o consumo realizado. |
| Restante previsto | Limite menos o consumo realizado e o comprometido. |
| Percentual | O realizado divide o consumo pelo limite. O previsto divide a soma do consumo e do comprometido pelo limite. |

Os avisos começam em 80%, distinguem limite atingido em 100% e indicam excedente acima de 100%. A barra representa a utilização prevista. Pagamentos de faturas pertencem ao caixa, e parcelas confirmadas compõem o consumo do mês de vencimento. O sistema avisa quando a geração de recorrências ainda está em andamento e mostra seu horizonte. Limites fora do horizonte continuam disponíveis para planejamento.

**Replicar mês anterior** copia apenas os limites ainda ausentes no mês de destino. A ação ignora categorias arquivadas. Alterações gravam novas revisões e preservam os limites anteriores. O seletor permite consultar meses antigos, com consumo atualizado quando há registros financeiros retroativos.

## Metas

Em **Planejamento → Metas financeiras**, defina nome, descrição, objetivo, prazo opcional e prioridade. Uma contribuição reserva saldo livre de uma conta. A retirada libera valor da mesma meta e conta. As duas ações ficam registradas no histórico de reservas e preservam saldo de caixa e resultado por competência.

O progresso divide o acumulado pelo objetivo. Se houver prazo, o valor mensal necessário divide o restante pelos meses de calendário entre o mês atual e o mês do prazo, inclusive, e arredonda para cima ao centavo. Quando o prazo vence, a interface indica quanto falta aportar. Uma meta pode acumular valor acima do objetivo. A barra visual termina em 100% e o rótulo mostra o percentual integral.

O mesmo saldo livre pode ser reservado uma vez. Uma saída efetiva que diminui o saldo abaixo das reservas libera a diferença na mesma transação, da alocação alterada mais recentemente à mais antiga, com desempate por identificador da meta. Cada liberação fica vinculada à movimentação que a causou e aparece no histórico da meta. Um ingresso posterior aumenta o saldo livre para novas contribuições.

## Dashboard e persistência

O dashboard exibe os orçamentos do mês selecionado e as metas ativas prioritárias. O saldo disponível desconta as reservas. A projeção usa o saldo de caixa realizado como base e exibe a disponibilidade atual para as contas selecionadas.

A migration `BudgetsAndGoalReservations` adiciona revisões de limite, metas, movimentos de reserva e comprovantes de idempotência. Chaves compostas mantêm as referências no espaço financeiro. Contribuições, retiradas e postagens de caixa usam o bloqueio transacional do espaço para conciliar disponibilidade. O PostgreSQL restringe a sequência de revisão e a unicidade da liberação automática por operação, meta e conta.

Os testes exercitam limites, percentuais, replicação, parcelas, recorrências, isolamento, contribuições concorrentes e reversão de uma postagem que falha durante a liberação da reserva. [Procedimento de migrations e testes](fundacao.md)
