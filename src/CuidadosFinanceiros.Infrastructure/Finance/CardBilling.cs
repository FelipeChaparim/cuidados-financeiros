using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class CardBilling(ApplicationDbContext database)
{
    public async Task CloseCardAsync(Guid spaceId, Guid cardId, DateTimeOffset now, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var space = await database.FinancialSpaces.FromSqlInterpolated(
            $"""SELECT * FROM espaco_financeiro WHERE id = {spaceId} FOR UPDATE""")
            .AsNoTracking().SingleAsync(token);
        var card = await database.CreditCards.AsNoTracking().SingleAsync(c => c.SpaceId == spaceId && c.Id == cardId, token);
        await CloseDueAsync(card, FinancialDates.LocalDate(now, space.TimeZone), now, token);
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        database.ChangeTracker.Clear();
    }

    internal async Task<CardInvoice> FindOrOpenAsync(CreditCard card, CardCycle cycle, CancellationToken token)
    {
        var existing = database.CardInvoices.Local.FirstOrDefault(i => i.SpaceId == card.SpaceId &&
            i.CardId == card.Id && i.CloseDate == cycle.Close) ??
            await database.CardInvoices.SingleOrDefaultAsync(i => i.SpaceId == card.SpaceId &&
                i.CardId == card.Id && i.CloseDate == cycle.Close, token);
        return existing ?? Open(card, cycle);
    }

    internal Task<decimal> ActiveTotalAsync(Guid spaceId, Guid invoiceId, CancellationToken token) =>
        database.CardInvoiceItems.Where(i => i.SpaceId == spaceId && i.InvoiceId == invoiceId &&
            i.CancelledAt == null).SumAsync(i => i.Amount, token);

    internal async Task CloseDueAsync(CreditCard card, DateOnly today, DateTimeOffset now, CancellationToken token)
    {
        var open = await database.CardInvoices.Where(i => i.SpaceId == card.SpaceId && i.CardId == card.Id &&
            i.ClosedAt == null && i.CloseDate < today).ToListAsync(token);
        if (open.Count == 0)
            return;

        var queue = new PriorityQueue<CardInvoice, DateOnly>();
        foreach (var invoice in open)
            queue.Enqueue(invoice, invoice.CloseDate);
        var carries = new Dictionary<Guid, decimal>();

        while (queue.TryDequeue(out var invoice, out _))
        {
            var total = await ActiveTotalAsync(card.SpaceId, invoice.Id, token) + carries.GetValueOrDefault(invoice.Id);
            invoice.Close(total, today, now);
            if (total >= 0)
                continue;

            var following = card.Cycle(invoice.CloseDate.AddDays(1));
            var next = await FindOrOpenAsync(card, following, token);
            next.RequireOpen();
            database.CardInvoiceItems.Add(CardInvoiceItem.Carry(next, invoice));
            carries[next.Id] = carries.GetValueOrDefault(next.Id) + total;
            if (next.CloseDate < today && !open.Contains(next))
            {
                open.Add(next);
                queue.Enqueue(next, next.CloseDate);
            }
        }
    }

    private CardInvoice Open(CreditCard card, CardCycle cycle)
    {
        var invoice = CardInvoice.Open(card, cycle);
        database.CardInvoices.Add(invoice);
        return invoice;
    }
}
