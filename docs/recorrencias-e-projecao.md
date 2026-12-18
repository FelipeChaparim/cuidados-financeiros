# Recorrências e projeção de saldo

Em **Planejamento → Recorrências**, proprietários e editores podem programar receitas ou despesas em conta e despesas em cartão. Uma despesa pode ser marcada como assinatura. Leitores consultam séries, ocorrências e projeções do espaço.

## Calendário e alterações

- A data inicial entra na programação. A data final é inclusiva e, quando informada com um limite de ocorrências, prevalece o primeiro término atingido.
- Semanal e quinzenal avançam sete e catorze dias. Mensal, bimestral, trimestral, semestral e anual avançam em meses de calendário. O intervalo personalizado aceita dias ou meses. Nos intervalos em meses, se o dia da âncora faltar, vale o último dia do mês. O mês seguinte volta ao dia da âncora quando possível.
- **Editar esta** ajusta data e valor de uma previsão. **Pular** cancela somente a ocorrência. Para caixa, a confirmação usa a movimentação vinculada e aceita o valor e a data efetivos.
- **Editar a partir desta** aplica o novo valor, destino ou calendário a partir da ocorrência selecionada. A quantidade do formulário conta a partir dessa ocorrência. Manter a data e a frequência propostas conserva a âncora original, inclusive em fevereiro. As ocorrências confirmadas e as exceções manuais permanecem com seus dados, mesmo quando a série muda ou termina.
- **Pausar** retira as previsões automáticas programadas a partir de hoje. Ao reativar, elas voltam pendentes nas datas originais, incluindo as que venceram durante a pausa. **Encerrar** torna essa suspensão definitiva. As pendências anteriores à data de suspensão permanecem disponíveis.

## Cartões e caixa

A previsão aparece no cartão e no ciclo provável de fatura. Se a data da compra prevista já passou, o cálculo a coloca no ciclo aberto atual e mantém a data original visível. Em **Confirmar compra**, o usuário informa data e valor efetivos. A confirmação registra uma compra à vista no ciclo aberto elegível e substitui a previsão na projeção. Ela compromete o limite conforme as regras do cartão. O caixa muda com a confirmação de uma movimentação direta ou com o registro da quitação da fatura.

**Planejamento → Projeção de saldo** parte do saldo realizado até hoje no fuso do espaço. Soma pendências de caixa pela data prevista e faturas em aberto pelo vencimento, considerando o crédito de ciclos anteriores uma vez. Vencidos entram no cálculo de hoje, com a data original no detalhamento. A consulta oferece horizontes de 3, 6 e 12 meses. As séries vigentes são simuladas além da janela configurada de geração. [Calendário e projeção financeira](calendario-e-projecao.md)

## Processamento e persistência

| Variável de ambiente | Padrão | Faixa |
| --- | --- | --- |
| `Recorrencias__HorizonDays` | 90 dias além de hoje, inclusive | 1 a 365 dias |
| `Recorrencias__PollMinutes` | 5 minutos | 1 a 60 minutos |

O serviço hospedado processa até 16 séries por espaço por passagem, com até 128 ocorrências por série. Cada transação grava o cursor e as alterações sob o mesmo bloqueio por espaço usado pelas operações financeiras. Falhas preservam a posição anterior. A próxima passagem retoma a geração a partir do cursor, priorizando séries há mais tempo sem processamento. A projeção tenta recuperar um lote sob demanda e informa quando o período ainda tem previsões pendentes de processamento.

A migration `RecurringTransactions` cria `serie_recorrente`, `versao_serie` e `ocorrencia_recorrente`. A chave da ocorrência combina espaço, série e sequência. O banco limita cada referência a movimentação ou compra a uma linha e exige que os vínculos permaneçam no mesmo espaço. A geração modifica somente previsões automáticas sem edição externa identificada pela versão da movimentação. Salvar uma série nova com a mesma chave e os mesmos dados retorna a série existente. A confirmação da compra e seu vínculo com a ocorrência são atômicos. Edições verificam a versão para rejeitar formulários desatualizados.

Aplique a migration seguindo o procedimento da [fundação](fundacao.md).
