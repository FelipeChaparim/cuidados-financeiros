using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class ReportPositionQueries(ApplicationDbContext database, CardQueries cards)
{
    internal async Task<ReportPosition[]> ReadAsync(Guid space, ReportFilter filter, DateOnly today, string timeZone,
        CancellationToken token)
    {
        var start = filter.From!.Value;
        var end = filter.To!.Value < today ? filter.To.Value : today;
        if (start > end) return [];

        var cash = await database.CashMovements.AsNoTracking().Where(m => m.SpaceId == space && m.EffectiveDate <= end &&
            (filter.AccountId == null || m.AccountId == filter.AccountId))
            .GroupBy(m => m.EffectiveDate < start ? (DateOnly?)null : m.EffectiveDate)
            .Select(bucket => new BalanceDelta(bucket.Key, bucket.Sum(m => m.Amount))).ToListAsync(token);

        var items = from item in cards.FinancialItems(space)
                    join attribution in cards.InvoiceAccounts(space) on item.Invoice.Id equals attribution.InvoiceId
                    where item.Item.EventDate <= end &&
                        (filter.CardId == null || item.Invoice.CardId == filter.CardId) &&
                        (filter.AccountId == null || attribution.AccountId == filter.AccountId)
                    select item.Item;
        var debt = await items.GroupBy(item => item.EventDate < start ? (DateOnly?)null : item.EventDate)
            .Select(bucket => new BalanceDelta(bucket.Key, bucket.Sum(item => item.Amount))).ToListAsync(token);
        var cancellations = await items.Where(item => item.CancelledAt != null).GroupBy(item => item.CancelledAt!.Value)
            .Select(bucket => new { At = bucket.Key, Amount = bucket.Sum(item => -item.Amount) }).ToListAsync(token);
        foreach (var cancellation in cancellations)
        {
            var date = FinancialDates.LocalDate(cancellation.At, timeZone);
            if (date <= end) debt.Add(new(date < start ? null : date, cancellation.Amount));
        }

        var settlements = from settlement in cards.Settlements(space)
                          join account in cards.InvoiceAccounts(space) on settlement.InvoiceId equals account.InvoiceId
                          where (filter.CardId == null || settlement.CardId == filter.CardId) &&
                              (filter.AccountId == null || account.AccountId == filter.AccountId)
                          select settlement;
        var operationIds = settlements.Select(s => s.PaymentId)
            .Concat(settlements.Where(s => s.UndoId != null).Select(s => s.UndoId!.Value));
        var installmentsPaid = await (from movement in database.CashMovements.AsNoTracking()
                                      where movement.SpaceId == space && movement.EffectiveDate <= end &&
                                          operationIds.Contains(movement.OperationId)
                                      group movement by movement.EffectiveDate < start ? (DateOnly?)null : movement.EffectiveDate into bucket
                                      select new BalanceDelta(bucket.Key, bucket.Sum(m => m.Amount))).ToListAsync(token);
        debt.AddRange(installmentsPaid);
        var realized = cash.Where(delta => delta.Date == null).Sum(delta => delta.Amount);
        var liability = debt.Where(delta => delta.Date == null).Sum(delta => delta.Amount);
        var cashByMonth = cash.Where(delta => delta.Date.HasValue).ToLookup(delta => FirstOfMonth(delta.Date!.Value));
        var debtByMonth = debt.Where(delta => delta.Date.HasValue).ToLookup(delta => FirstOfMonth(delta.Date!.Value));

        return MonthStarts(start, end).Select(month =>
        {
            realized += cashByMonth[month].Sum(delta => delta.Amount);
            liability += debtByMonth[month].Sum(delta => delta.Amount);
            var lastDay = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
            return new ReportPosition(lastDay < end ? lastDay : end, realized, liability);
        }).ToArray();
    }

    internal static IEnumerable<DateOnly> MonthStarts(DateOnly start, DateOnly end)
    {
        var first = FirstOfMonth(start);
        var count = (end.Year - first.Year) * 12 + end.Month - first.Month + 1;
        return Enumerable.Range(0, count).Select(first.AddMonths);
    }

    internal static DateOnly FirstOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private sealed record BalanceDelta(DateOnly? Date, decimal Amount);
}
