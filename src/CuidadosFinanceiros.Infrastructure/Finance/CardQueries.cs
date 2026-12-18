using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record InvoiceSummary(Guid Id, DateOnly Close, DateOnly Due, bool Closed, decimal Total, bool Paid)
{
    public decimal Outstanding => Paid ? 0 : CardMath.Due(Total);

    public string Status(DateOnly today) => Paid ? "Paga"
        : today > Due && Outstanding > 0 ? "Atrasada"
        : Closed && Total < 0 ? "Crédito transferido"
        : Closed && Total == 0 ? "Sem saldo"
        : Closed ? "Fechada"
        : today > Close ? "A fechar" : "Aberta";
}

public sealed record CardOverview(CreditCard Card, decimal Exposure)
{
    public decimal Available => CardMath.Available(Card.Limit, Exposure);
    public decimal Credit => CardMath.Credit(Exposure);
}

public sealed record CardDetails(CardOverview Summary, CardCycle CurrentCycle, IReadOnlyList<InvoiceSummary> Invoices,
    IReadOnlyList<CardPurchase> Purchases, IReadOnlyList<CardCommitment> Commitments,
    IReadOnlyList<CardForecast> RecurringForecasts);
public sealed record InvoiceLine(Guid Id, Guid? PurchaseId, InvoiceItemKind Kind, int? Number, decimal Amount,
    DateOnly OriginalDate, DateOnly EventDate, string Description, string? Category, bool Cancelled, string? Note);
public sealed record InvoicePaymentView(Guid OperationId, string AccountName, DateOnly Date, decimal Amount,
    Guid? ReversalId, DateOnly? ReversalDate);
public sealed record InvoiceDetails(CreditCard Card, InvoiceSummary Summary, Guid? SuggestedAccountId, string? SuggestedAccount,
    IReadOnlyList<InvoiceLine> Lines, IReadOnlyList<InvoicePaymentView> Payments, IReadOnlyList<CardForecast> RecurringForecasts)
{
    public InvoicePaymentView? ActivePayment => Payments.FirstOrDefault(p => p.ReversalId is null);
}
public sealed record PurchaseLine(InvoiceLine Item, Guid InvoiceId, DateOnly Due, bool CanCancel, decimal Refunded);
public sealed record PurchaseDetails(CreditCard Card, CardPurchase Purchase, string Category, IReadOnlyList<PurchaseLine> Lines,
    IReadOnlyList<InvoiceLine> Refunds, string? Author)
{
    public decimal Refundable => Lines.Where(line => !line.Item.Cancelled).Sum(line => line.Item.Amount - line.Refunded);
}
public sealed record CardCommitment(DateOnly Month, Guid CategoryId, string Category, decimal Amount);

public sealed class CardQueries(ApplicationDbContext database, RecurringQueries recurring, IOptions<RecurringOptions> options)
{
    public async Task<IReadOnlyList<CardOverview>> ListAsync(Guid space, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var position = await ReadPositionAsync(space, token);
        await transaction.CommitAsync(token);
        return position.Cards;
    }

    internal async Task<Position> ReadPositionAsync(Guid space, CancellationToken token)
    {
        var cards = await database.CreditCards.AsNoTracking().Where(c => c.SpaceId == space)
            .OrderBy(c => c.Name).ThenBy(c => c.Id).ToListAsync(token);
        if (cards.Count == 0) return new([], []);
        var invoices = await Statements(space).Where(i => !i.Paid && (!i.Closed || i.Total > 0)).ToListAsync(token);
        var exposure = invoices.ToLookup(i => i.CardId);
        return new(cards.Select(card => new CardOverview(card, exposure[card.Id]
            .Sum(i => Exposure(i.Closed, i.Paid, i.Total)))).ToArray(), invoices);
    }

    public async Task<CardDetails?> CardAsync(Guid space, Guid cardId, DateOnly today, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var card = await FindCardAsync(space, cardId, token);
        if (card is null) return null;

        var invoices = await Statements(space).Where(i => i.CardId == cardId).OrderBy(i => i.Close)
            .Select(i => new InvoiceSummary(i.Id, i.Close, i.Due, i.Closed, i.Total, i.Paid)).ToListAsync(token);
        var purchases = await database.CardPurchases.AsNoTracking().Where(p => p.SpaceId == space && p.CardId == cardId)
            .OrderByDescending(p => p.PurchaseDate).ThenBy(p => p.Id).ToListAsync(token);
        var commitments = await MonthlyCommitmentsAsync(space, cardId, token);
        var recurringForecasts = await recurring.CardForecastsAsync(space, cardId, today, today.AddDays(options.Value.HorizonDays), token);
        await transaction.CommitAsync(token);

        var exposure = invoices.Sum(i => Exposure(i.Closed, i.Paid, i.Total));
        return new(new CardOverview(card, exposure), card.Cycle(today), invoices, purchases, commitments, recurringForecasts);
    }

    public async Task<InvoiceDetails?> InvoiceAsync(Guid space, Guid cardId, Guid invoiceId, DateOnly today, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var card = await FindCardAsync(space, cardId, token);
        if (card is null) return null;
        var invoice = await Statements(space).SingleOrDefaultAsync(i => i.CardId == cardId && i.Id == invoiceId, token);
        if (invoice is null) return null;

        var lines = await Lines(space).Where(i => i.InvoiceId == invoiceId)
            .OrderBy(i => i.Kind).ThenBy(i => i.EventDate).ThenBy(i => i.Id)
            .Select(i => new InvoiceLine(i.Id, i.PurchaseId, i.Kind, i.Number, i.Amount, i.OriginalDate,
                i.EventDate, i.Description, i.Category, i.Cancelled, i.Note)).ToListAsync(token);
        var payments = await (from payment in database.CardInvoicePayments.AsNoTracking()
                              join cash in database.CashOperations on new { payment.SpaceId, Id = payment.OperationId }
                                  equals new { cash.SpaceId, cash.Id }
                              join account in database.FinancialAccounts on new { cash.SpaceId, Id = cash.AccountId }
                                  equals new { account.SpaceId, account.Id }
                              where payment.SpaceId == space && payment.InvoiceId == invoiceId
                              orderby cash.RecordedAt descending
                              select new InvoicePaymentView(cash.Id, account.Name, cash.EffectiveDate!.Value, cash.Amount,
                                  payment.ReversalOperationId, database.CashOperations.Where(r => r.SpaceId == space &&
                                      r.Id == payment.ReversalOperationId).Select(r => r.EffectiveDate).FirstOrDefault()))
                              .ToListAsync(token);
        var suggested = await database.FinancialAccounts.Where(a => a.SpaceId == space && a.Id == invoice.SuggestedAccountId)
            .Select(a => a.Name).FirstOrDefaultAsync(token);
        var recurringForecasts = invoice.Closed || today > invoice.Close ? [] :
            (await recurring.CardForecastsAsync(space, cardId, today, today.AddDays(options.Value.HorizonDays), token))
            .Where(f => f.Cycle.Close == invoice.Close).ToArray();

        await transaction.CommitAsync(token);
        return new(card, new InvoiceSummary(invoice.Id, invoice.Close, invoice.Due, invoice.Closed, invoice.Total, invoice.Paid),
            invoice.SuggestedAccountId, suggested, lines, payments, recurringForecasts);
    }

    public async Task<PurchaseDetails?> PurchaseAsync(Guid space, Guid cardId, Guid purchaseId, DateOnly today, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var card = await FindCardAsync(space, cardId, token);
        var purchase = await database.CardPurchases.AsNoTracking().SingleOrDefaultAsync(p => p.SpaceId == space &&
            p.CardId == cardId && p.Id == purchaseId, token);
        if (card is null || purchase is null) return null;

        var category = await database.Categories.Where(c => c.SpaceId == space && c.Id == purchase.CategoryId)
            .Select(c => c.Name).SingleAsync(token);
        var author = await database.SpaceAuditEvents.AsNoTracking().Where(e => e.SpaceId == space &&
                e.ResourceId == purchaseId && e.Action == "compra_cartao_registrada")
            .OrderBy(e => e.OccurredAt).Select(e => (Guid?)e.ActorId).FirstOrDefaultAsync(token);
        var label = author is { } actor ? (await ParticipantIdentity.LabelsAsync(database, space, [actor], token))[actor] : null;
        var lines = await (from item in Lines(space)
                           join invoice in database.CardInvoices.Where(f => f.SpaceId == space) on item.InvoiceId equals invoice.Id
                           where invoice.SpaceId == space && item.PurchaseId == purchaseId
                           orderby item.Number, item.EventDate, item.Id
                           select new { Item = item, invoice.DueDate, invoice.CloseDate, invoice.ClosedAt })
                           .ToListAsync(token);
        var refunds = lines.Where(i => i.Item.SourceItemId is not null).ToLookup(i => i.Item.SourceItemId!.Value);
        var scheduled = lines.Where(i => i.Item.Kind == InvoiceItemKind.Installment).Select(i =>
        {
            var refunded = refunds[i.Item.Id].Sum(r => -r.Item.Amount);
            return new PurchaseLine(ToLine(i.Item), i.Item.InvoiceId, i.DueDate,
                !i.Item.Cancelled && refunded == 0 && i.ClosedAt is null && today <= i.CloseDate, refunded);
        }).ToArray();
        await transaction.CommitAsync(token);
        return new(card, purchase, category, scheduled, refunds.SelectMany(r => r).Select(i => ToLine(i.Item)).ToArray(), label);
    }

    public Task<List<MovementAccount>> AccountsAsync(Guid space, CancellationToken token) =>
        database.FinancialAccounts.Where(a => a.SpaceId == space && a.ArchivedAt == null).OrderBy(a => a.Name)
            .Select(a => new MovementAccount(a.Id, a.Name, false)).ToListAsync(token);

    public Task<List<MovementCategory>> CategoriesAsync(Guid space, CancellationToken token) =>
        database.Categories.Where(c => c.SpaceId == space && c.Kind == CategoryKind.Expense && c.ArchivedAt == null)
            .OrderBy(c => c.Name).Select(c => new MovementCategory(c.Id, c.Name,
                database.Categories.Where(p => p.SpaceId == space && p.Id == c.ParentId).Select(p => p.Name).FirstOrDefault(),
                c.Kind, false)).ToListAsync(token);

    public async Task<IReadOnlyList<CardCommitment>> MonthlyCommitmentsAsync(Guid space, Guid? cardId, CancellationToken token)
    {
        var amounts = await (from item in CompetenceItems(space)
                             where cardId == null || item.CardId == cardId
                             group item by new { item.Due.Year, item.Due.Month, Id = item.CategoryId, Name = item.CategoryName } into pair
                             orderby pair.Key.Year, pair.Key.Month, pair.Key.Name
                             select new { pair.Key.Year, pair.Key.Month, pair.Key.Id, pair.Key.Name, Amount = pair.Sum(i => i.Amount) })
                             .ToListAsync(token);
        return amounts.Select(a => new CardCommitment(new DateOnly(a.Year, a.Month, 1), a.Id, a.Name, a.Amount)).ToArray();
    }

    internal IQueryable<CardCompetenceItem> CompetenceItems(Guid space) =>
        from entry in FinancialItems(space)
        join category in database.Categories on new { entry.Item.SpaceId, Id = entry.Item.CategoryId }
            equals new { category.SpaceId, Id = (Guid?)category.Id }
        where entry.Item.CancelledAt == null
        select new CardCompetenceItem
        {
            CardId = entry.Invoice.CardId, Due = entry.Invoice.DueDate, CategoryId = category.Id, CategoryName = category.Name,
            ParentId = category.ParentId, Amount = entry.Item.Amount
        };

    internal IQueryable<CardFinancialItem> FinancialItems(Guid space) =>
        from item in database.CardInvoiceItems.AsNoTracking()
        join invoice in database.CardInvoices.AsNoTracking() on new { item.SpaceId, Id = item.InvoiceId }
            equals new { invoice.SpaceId, invoice.Id }
        join purchase in database.CardPurchases.AsNoTracking() on new { item.SpaceId, Id = item.PurchaseId }
            equals new { purchase.SpaceId, Id = (Guid?)purchase.Id }
        where item.SpaceId == space && (item.Kind == InvoiceItemKind.Installment || item.Kind == InvoiceItemKind.Refund)
        select new CardFinancialItem { Item = item, Invoice = invoice, Purchase = purchase };

    internal IQueryable<InvoiceSettlement> Settlements(Guid space) =>
        from payment in database.CardInvoicePayments.AsNoTracking()
        join invoice in database.CardInvoices.AsNoTracking() on new { payment.SpaceId, Id = payment.InvoiceId }
            equals new { invoice.SpaceId, invoice.Id }
        join operation in database.CashOperations.AsNoTracking() on new { payment.SpaceId, Id = payment.OperationId }
            equals new { operation.SpaceId, operation.Id }
        where payment.SpaceId == space
        select new InvoiceSettlement
        {
            InvoiceId = invoice.Id, CardId = invoice.CardId, PaymentId = operation.Id, UndoId = payment.ReversalOperationId,
            Due = invoice.DueDate, AccountId = operation.AccountId, Amount = operation.Amount
        };

    internal IQueryable<InvoiceAttribution> InvoiceAccounts(Guid space) =>
        from invoice in database.CardInvoices.AsNoTracking()
        where invoice.SpaceId == space
        let paidFrom = Settlements(space).Where(s => s.InvoiceId == invoice.Id && s.UndoId == null)
            .Select(s => (Guid?)s.AccountId).FirstOrDefault()
        select new InvoiceAttribution { InvoiceId = invoice.Id, AccountId = paidFrom ?? invoice.SuggestedAccountId, Paid = paidFrom != null };

    public Task<CreditCard?> FindCardAsync(Guid space, Guid id, CancellationToken token) =>
        database.CreditCards.AsNoTracking().SingleOrDefaultAsync(c => c.SpaceId == space && c.Id == id, token);

    internal IQueryable<Statement> Statements(Guid space) => database.CardInvoices.AsNoTracking()
        .Where(i => i.SpaceId == space).Select(i => new Statement
        {
            Id = i.Id, CardId = i.CardId, Close = i.CloseDate, Due = i.DueDate, Closed = i.ClosedAt.HasValue,
            Total = i.ClosedTotal ?? database.CardInvoiceItems.Where(item => item.SpaceId == space && item.InvoiceId == i.Id &&
                item.CancelledAt == null).Sum(item => item.Amount),
            Paid = database.CardInvoicePayments.Any(p => p.SpaceId == space && p.InvoiceId == i.Id && p.ReversalOperationId == null),
            SuggestedAccountId = i.SuggestedAccountId
        });

    internal async Task<ILookup<Guid, InvoiceComponent>> InvoiceComponentsAsync(Guid space, Guid[] invoiceIds, CancellationToken token)
    {
        if (invoiceIds.Length == 0) return Array.Empty<InvoiceComponent>().ToLookup(item => item.InvoiceId);
        var rows = await (from item in database.CardInvoiceItems.AsNoTracking()
                          join purchase in database.CardPurchases.AsNoTracking() on new { item.SpaceId, Id = item.PurchaseId }
                              equals new { purchase.SpaceId, Id = (Guid?)purchase.Id } into linked
                          from purchase in linked.DefaultIfEmpty()
                          where item.SpaceId == space && invoiceIds.Contains(item.InvoiceId) &&
                              item.CancelledAt == null && item.CategoryId != null
                          group item by new
                          {
                              item.InvoiceId, CategoryId = item.CategoryId!.Value,
                              Split = item.Kind == InvoiceItemKind.Installment && purchase != null && purchase.InstallmentCount > 1
                          } into bucket
                          select new InvoiceComponent(bucket.Key.InvoiceId, bucket.Key.CategoryId,
                              bucket.Key.Split ? bucket.Sum(item => item.Amount) : 0m)).ToListAsync(token);
        return rows.ToLookup(item => item.InvoiceId);
    }

    private IQueryable<Line> Lines(Guid space) =>
        from item in database.CardInvoiceItems.AsNoTracking()
        where item.SpaceId == space
        let purchase = database.CardPurchases.FirstOrDefault(p => p.SpaceId == space && p.Id == item.PurchaseId)
        select new Line
        {
            Id = item.Id, InvoiceId = item.InvoiceId, PurchaseId = item.PurchaseId, SourceItemId = item.SourceItemId,
            Kind = item.Kind, Number = item.InstallmentNumber, Amount = item.Amount,
            OriginalDate = purchase == null ? item.EventDate : purchase.PurchaseDate, EventDate = item.EventDate,
            Description = purchase == null ? "Crédito da fatura anterior" : purchase.Description,
            Category = database.Categories.Where(c => c.SpaceId == space && c.Id == item.CategoryId).Select(c => c.Name).FirstOrDefault(),
            Cancelled = item.CancelledAt != null, Note = item.CancellationReason ?? item.Note
        };

    private static InvoiceLine ToLine(Line item) => new(item.Id, item.PurchaseId, item.Kind, item.Number, item.Amount,
        item.OriginalDate, item.EventDate, item.Description, item.Category, item.Cancelled, item.Note);

    private static decimal Exposure(bool closed, bool paid, decimal total) => paid ? 0 : closed ? CardMath.Due(total) : total;

    internal sealed record Position(IReadOnlyList<CardOverview> Cards, IReadOnlyList<Statement> Invoices);
    internal sealed record InvoiceComponent(Guid InvoiceId, Guid CategoryId, decimal Installments);
    internal sealed class CardFinancialItem
    {
        public CardInvoiceItem Item { get; init; } = null!;
        public CardInvoice Invoice { get; init; } = null!;
        public CardPurchase Purchase { get; init; } = null!;
    }
    internal sealed class InvoiceSettlement
    {
        public Guid InvoiceId { get; init; }
        public Guid CardId { get; init; }
        public Guid PaymentId { get; init; }
        public Guid? UndoId { get; init; }
        public Guid AccountId { get; init; }
        public DateOnly Due { get; init; }
        public decimal Amount { get; init; }
    }
    internal sealed class InvoiceAttribution
    {
        public Guid InvoiceId { get; init; }
        public Guid? AccountId { get; init; }
        public bool Paid { get; init; }
    }

    internal sealed class CardCompetenceItem
    {
        public Guid CardId { get; init; }
        public DateOnly Due { get; init; }
        public Guid CategoryId { get; init; }
        public string CategoryName { get; init; } = null!;
        public Guid? ParentId { get; init; }
        public decimal Amount { get; init; }
    }

    internal sealed class Statement
    {
        public Guid Id { get; init; }
        public Guid CardId { get; init; }
        public DateOnly Close { get; init; }
        public DateOnly Due { get; init; }
        public bool Closed { get; init; }
        public decimal Total { get; init; }
        public bool Paid { get; init; }
        public Guid? SuggestedAccountId { get; init; }
    }

    private sealed class Line
    {
        public Guid Id { get; init; }
        public Guid InvoiceId { get; init; }
        public Guid? PurchaseId { get; init; }
        public Guid? SourceItemId { get; init; }
        public InvoiceItemKind Kind { get; init; }
        public int? Number { get; init; }
        public decimal Amount { get; init; }
        public DateOnly OriginalDate { get; init; }
        public DateOnly EventDate { get; init; }
        public string Description { get; init; } = null!;
        public string? Category { get; init; }
        public bool Cancelled { get; init; }
        public string? Note { get; init; }
    }
}
