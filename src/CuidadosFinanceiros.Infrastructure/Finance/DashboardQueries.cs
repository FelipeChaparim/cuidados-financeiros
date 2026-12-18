using System.Data;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record DailyBalance(DateOnly Date, decimal Balance);
public sealed record MonthlyPayables(DateOnly Month, decimal Direct, decimal Invoices);
public sealed record FinancialDashboard(SpaceSummary Space, DateOnly Month, DateOnly PeriodEnd,
    BalanceProjection Projection, IReadOnlyList<MonthlyResult> Results, IReadOnlyList<CategoryExpense> Expenses,
    IReadOnlyList<DailyBalance> CashTrend, PayableCounts Payables, int OpenInvoices, decimal OpenInvoiceAmount,
    IReadOnlyList<MonthlyPayables> FuturePayables, IReadOnlyList<ProjectedEntry> Upcoming,
    IReadOnlyList<MovementRow> Recent, IReadOnlyList<AccountSummary> Accounts, IReadOnlyList<CardOverview> Cards,
    IReadOnlyList<BudgetItem> Budgets, IReadOnlyList<GoalOverview> Goals)
{
    public MonthlyResult Selected => Results[^1];
    public decimal RemainingLimits => Cards.Sum(c => c.Available);
    public decimal Committed => FuturePayables.Sum(month => month.Direct + month.Invoices);
    public decimal Reserved => Projection.Reserved;
    public decimal Available => Projection.Available;
}

public sealed class DashboardQueries(ApplicationDbContext database, SpaceAccess spaces, TimeProvider clock,
    RecurringEngine recurring, ProjectionQueries projection, AccountCatalog accounts, CardQueries cards,
    CompetenceQueries competence, MovementQueries movements, BudgetService budgets, GoalService goals)
{
    public async Task<FinancialDashboard?> ReadAsync(Guid actor, Guid spaceId, DateOnly? selected, CancellationToken token)
    {
        var visible = await spaces.FindAsync(actor, spaceId, token);
        if (visible is null) return null;
        var today = FinancialDates.LocalDate(clock.GetUtcNow(), visible.TimeZone);
        var currentMonth = new DateOnly(today.Year, today.Month, 1);
        var month = selected is { } requested ? new DateOnly(requested.Year, requested.Month, 1) : currentMonth;
        if (month > currentMonth) return null;
        var through = recurring.Horizon(today);
        await projection.PrepareAsync(spaceId, through, token);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var space = await spaces.FindAsync(actor, spaceId, token);
        if (space is null) return null;

        var balances = await accounts.ListAsync(spaceId, today, token);
        var cardPosition = await cards.ReadPositionAsync(spaceId, token);
        var forecast = await projection.ReadAsync(spaceId, today, through, [], balances, cardPosition, token);
        var monthsBack = Math.Min(5, (month.Year - 1) * 12 + month.Month - 1);
        var (results, expenses, booked) = await competence.ReadAsync(spaceId, month.AddMonths(-monthsBack), month, today, token);
        var budgetSummary = await budgets.DashboardAsync(spaceId, month, today, through, booked, token);
        var goalSummary = await goals.DashboardAsync(spaceId, token);
        var periodEnd = month == currentMonth ? today : month.AddMonths(1).AddDays(-1);
        var trend = await CashTrendAsync(spaceId, month, periodEnd, token);
        var recent = await movements.RecentAsync(spaceId, month, periodEnd, token);
        var payables = await movements.CountPayablesAsync(spaceId, today, token);
        await transaction.CommitAsync(token);

        var invoices = cardPosition.Invoices.Where(i => i.Total > 0).ToArray();
        var future = forecast.Days.GroupBy(day => new DateOnly(day.Date.Year, day.Date.Month, 1))
            .Select(bucket => new MonthlyPayables(bucket.Key,
                bucket.SelectMany(day => day.Entries).Sum(entry => entry.DirectPayable),
                bucket.SelectMany(day => day.Entries).Where(entry => entry.Invoice).Sum(entry => entry.Payable))).ToArray();
        var upcoming = forecast.Days.SelectMany(day => day.Entries)
            .Where(entry => entry.Date >= today && entry.Payable > 0)
            .Take(7).ToArray();
        return new(space, month, periodEnd, forecast, results, expenses, trend, payables,
            invoices.Length, invoices.Sum(i => i.Total), future, upcoming, recent,
            balances.Where(a => !a.Archived).ToArray(), cardPosition.Cards, budgetSummary, goalSummary);
    }

    private async Task<DailyBalance[]> CashTrendAsync(Guid spaceId, DateOnly from, DateOnly through, CancellationToken token)
    {
        var totals = await database.CashMovements.Where(m => m.SpaceId == spaceId && m.EffectiveDate <= through)
            .GroupBy(m => m.EffectiveDate < from ? (DateOnly?)null : m.EffectiveDate)
            .Select(bucket => new { Date = bucket.Key, Amount = bucket.Sum(m => m.Amount) }).ToListAsync(token);
        var balance = totals.Where(row => row.Date == null).Sum(row => row.Amount);
        var changes = totals.Where(row => row.Date.HasValue).ToDictionary(row => row.Date!.Value, row => row.Amount);
        return Enumerable.Range(0, through.DayNumber - from.DayNumber + 1).Select(offset =>
        {
            var date = from.AddDays(offset);
            balance += changes.GetValueOrDefault(date);
            return new DailyBalance(date, balance);
        }).ToArray();
    }
}
