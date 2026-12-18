# Calendário e projeção financeira

## Calendário

Em **Planejamento → Calendário**, as visualizações **Mês** e **Lista** compartilham filtros, mês de referência e os mesmos lançamentos. A grade mostra a quantidade de registros por dia e abre o detalhe do dia na lista. Contas e categorias podem ser combinadas. Uma categoria principal inclui as subcategorias. Uma fatura com item da categoria selecionada aparece pelo saldo integral do ciclo, pois o pagamento é uma obrigação única.

As pendências aparecem no vencimento original, e os lançamentos realizados aparecem na data efetiva. O bloco **Em atraso** reúne pendências de qualquer mês que venceram antes de hoje e respeita os filtros. Uma fatura quitada sai das obrigações, e a quitação aparece como movimentação realizada na sua data efetiva.

Proprietários e editores podem abrir a confirmação de pagamentos, recebimentos, transferências e quitação de faturas nos fluxos dos módulos existentes. Esses fluxos pedem o valor e a data efetivos e validam permissões e situação no servidor. Uma estimativa de recorrência fora da janela materializada leva aos detalhes da série. Séries fora dos próximos 12 meses ficam disponíveis no calendário pelos lançamentos que já foram registrados.

## Projeção

Em **Planejamento → Projeção de saldo**, escolha visão diária ou mensal e horizonte de 3, 6 ou 12 meses. O período inclui hoje e a data correspondente após esse número de meses, com ajuste para o último dia de um mês mais curto. A visão mensal destaca o menor saldo diário e o saldo ao fim da parte do mês coberta pelo horizonte.

- O saldo inicial é o caixa realizado até hoje no fuso do espaço. Reservas para metas influenciam a disponibilidade atual exibida separadamente.
- Receitas e despesas pendentes entram no vencimento. Atrasados entram no cálculo de hoje, com valores e datas originais discriminados.
- A projeção inclui o valor líquido previsto da fatura no vencimento, com transporte de créditos entre ciclos quando aplicável. Parcelas e compras recorrentes previstas são componentes da fatura. A quitação efetivada já está no caixa.
- No consolidado, o principal das transferências internas se anula e as tarifas permanecem como despesa. A seleção de contas aplica os movimentos às contas correspondentes e exibe separadamente faturas sem conta sugerida.
- O comprometimento mensal divide as despesas, tarifas e faturas previstas pelas receitas previstas do mês, considerando as datas cobertas a partir de hoje. Atrasados aparecem em separado. O indicador fica indisponível quando o mês não tem receita prevista.
- Períodos deficitários reúnem dias consecutivos com saldo final projetado abaixo de zero. O menor saldo diário do mês revela déficits temporários, mesmo quando o mês termina positivo.

Ambas as telas usam a consulta compartilhada de compromissos. Dentro da janela configurada de recorrências, a consulta usa ocorrências materializadas e sinaliza quando o processamento está incompleto. Fora dela, a consulta calcula estimativas conforme as regras, datas finais, limites de ocorrências e exceções já registradas. Consultar um horizonte mais longo preserva a janela de geração do serviço hospedado. A próxima consulta sempre reflete as alterações financeiras registradas.
