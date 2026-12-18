namespace CuidadosFinanceiros.Domain.Finance;

public enum InvoiceItemKind { Installment = 1, Refund = 2, CreditCarry = 3 }

public sealed class CardInvoice
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid CardId { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly CloseDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public Guid? SuggestedAccountId { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public decimal? ClosedTotal { get; private set; }

    private CardInvoice() { }

    public static CardInvoice Open(CreditCard card, CardCycle cycle) => new()
    {
        SpaceId = card.SpaceId, CardId = card.Id, Id = Guid.NewGuid(),
        StartDate = cycle.Start, CloseDate = cycle.Close, DueDate = cycle.Due, SuggestedAccountId = card.DefaultAccountId
    };

    public void SuggestAccount(Guid? id) => SuggestedAccountId = id;

    public void Close(decimal total, DateOnly today, DateTimeOffset now)
    {
        if (ClosedAt is not null)
            return;
        if (today <= CloseDate)
            throw new CatalogRuleException("A fatura fecha a partir do dia seguinte ao encerramento do ciclo.");

        ClosedTotal = total;
        ClosedAt = now;
    }

    public void RequireOpen()
    {
        if (ClosedAt is not null)
            throw new CatalogRuleException("Os itens de uma fatura fechada ficam congelados.");
    }
}

public sealed class CardInvoiceItem
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid? PurchaseId { get; private set; }
    public Guid? CategoryId { get; private set; }
    public Guid? SourceItemId { get; private set; }
    public Guid? SourceInvoiceId { get; private set; }
    public int? InstallmentNumber { get; private set; }
    public InvoiceItemKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly EventDate { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationReason { get; private set; }

    private CardInvoiceItem() { }

    public static CardInvoiceItem Installment(CardInvoice invoice, CardPurchase purchase, int number, decimal amount)
    {
        invoice.RequireOpen();
        return new CardInvoiceItem
        {
            SpaceId = invoice.SpaceId, InvoiceId = invoice.Id, Id = Guid.NewGuid(), PurchaseId = purchase.Id,
            CategoryId = purchase.CategoryId, InstallmentNumber = number, Kind = InvoiceItemKind.Installment,
            Amount = amount, EventDate = purchase.PurchaseDate
        };
    }

    public static CardInvoiceItem Refund(CardInvoice invoice, CardInvoiceItem source, decimal amount, DateOnly date, string reason)
    {
        invoice.RequireOpen();
        return new CardInvoiceItem
        {
            SpaceId = invoice.SpaceId, InvoiceId = invoice.Id, Id = Guid.NewGuid(), PurchaseId = source.PurchaseId,
            CategoryId = source.CategoryId, SourceItemId = source.Id, Kind = InvoiceItemKind.Refund, Amount = -amount,
            EventDate = date, Note = reason
        };
    }

    public static CardInvoiceItem Carry(CardInvoice invoice, CardInvoice source) => new()
    {
        SpaceId = invoice.SpaceId, InvoiceId = invoice.Id, Id = Guid.NewGuid(), SourceInvoiceId = source.Id,
        Kind = InvoiceItemKind.CreditCarry, Amount = source.ClosedTotal!.Value, EventDate = source.CloseDate
    };

    public void Cancel(CardInvoice invoice, DateTimeOffset now, bool hasRefund, string reason)
    {
        invoice.RequireOpen();
        if (Kind != InvoiceItemKind.Installment || hasRefund)
            throw new CatalogRuleException("Cancelamentos exigem parcelas abertas sem estorno associado.");
        CancelledAt ??= now;
        CancellationReason ??= reason;
    }
}

public sealed class CardInvoicePayment
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid OperationId { get; private set; }
    public Guid? ReversalOperationId { get; private set; }

    private CardInvoicePayment() { }

    public CardInvoicePayment(CardInvoice invoice, CashOperation operation)
    {
        SpaceId = invoice.SpaceId;
        Id = Guid.NewGuid();
        InvoiceId = invoice.Id;
        OperationId = operation.Id;
    }

    public void Reverse(CashOperation operation) => ReversalOperationId = operation.Id;
}
