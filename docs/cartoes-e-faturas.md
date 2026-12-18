# Cartões de crédito e faturas

O menu **Cartões de crédito** reúne os cartões do espaço autenticado, limites, compras e faturas. Proprietários e editores registram operações. Leitores consultam os dados do espaço. O cadastro guarda bandeira, cor e até quatro dígitos opcionais para identificação.

## Ciclos, parcelas e orçamento

- Uma compra à vista tem uma parcela. O sistema aceita até 120 parcelas positivas e distribui os centavos excedentes a partir da primeira. R$ 100,00 em três parcelas gera R$ 33,34, R$ 33,33 e R$ 33,33.
- O dia de fechamento ainda pertence ao ciclo. Para meses mais curtos, fechamento e vencimento se ajustam ao último dia. O vencimento ocorre na primeira ocorrência ajustada do dia configurado que seja posterior ao fechamento. Após a primeira compra, os dias do ciclo ficam estáveis.
- Compras informadas com atraso preservam a data original e entram no primeiro ciclo aberto elegível. Parcelas e estornos categorizados são agregados pelo mês de vencimento da fatura. A consulta de comprometimento mensal exclui parcelas canceladas, créditos transportados e pagamentos.
- Compras comprometem o limite, inclusive pelas parcelas futuras. O saldo bancário é afetado no registro da quitação. O limite informado pode ser excedido e o saldo credor é exibido à parte.
- Compras recorrentes previstas aparecem no cartão e na fatura provável como estimativas. A confirmação manual registra uma compra à vista no ciclo aberto elegível e passa a comprometer o limite. [Recorrências e projeção de saldo](recorrencias-e-projecao.md)

## Fechamento e quitação

O processamento periódico fecha as faturas elegíveis em ordem cronológica. As operações que dependem do fechamento também atualizam os ciclos vencidos na própria transação. A fatura fechada conserva seus itens e total assinado. Um crédito líquido passa uma vez para a fatura seguinte com vínculo de origem. A obrigação em atraso permanece na fatura original.

O pagamento integral usa a conta efetivamente selecionada. Cada fatura recebe inicialmente a conta padrão vigente do cartão, e a sugestão pode ser alterada enquanto a fatura estiver em aberto ou a pagar. O pagamento gera uma saída no livro-caixa sem categoria de despesa e libera o limite correspondente. O estorno do pagamento gera a contrapartida na mesma conta ativa e restabelece a obrigação, preservando o histórico. O fluxo desta versão cobre quitação integral e sua correção. Pagamento mínimo, rotativo e renegociação estão fora do escopo.

Parcelas abertas sem estorno associado podem ser canceladas individualmente ou em conjunto. Estornos parciais ou totais geram crédito categorizado em uma fatura aberta e mantêm vínculo com as parcelas de origem. O crédito total fica limitado ao saldo estornável da compra.

## Persistência

A migration `CreditCardsAndInvoices` adiciona cartões, compras, faturas, itens, pagamentos e comprovantes de idempotência. As referências incluem o espaço. A quitação, seu movimento bancário e o comprovante de reenvio são gravados juntos. Um índice único limita cada fatura a um pagamento integral ativo. A auditoria registra as ações manuais. O fechamento automático deixa a data e o total congelados na fatura.
