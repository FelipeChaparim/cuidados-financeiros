using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class ProjectionSummaryTests
{
    [Fact]
    public void MonthChangeAndZeroBalanceSplitDeficitPeriods()
    {
        var date = new DateOnly(2028, 2, 28);
        ProjectionDay[] days =
        [
            new(date, -1m, []), new(date.AddDays(1), -7m, []), new(date.AddDays(2), 0m, []),
            new(date.AddDays(3), -2m, []), new(date.AddDays(4), 3m, [])
        ];
        Assert.Equal([new DeficitPeriod(date, new(2028, 2, 29), -7m),
            new DeficitPeriod(new(2028, 3, 2), new(2028, 3, 2), -2m)], ProjectionSummary.Deficits(days));
        var projection = new BalanceProjection(date, date.AddDays(4), 0, false, [], days, []);
        var months = ProjectionSummary.ByMonth(projection);
        Assert.Equal([new DateOnly(2028, 2, 1), new DateOnly(2028, 3, 1)], months.Select(month => month.Month));
        Assert.Equal([-7m, -2m], months.Select(month => month.MinimumBalance));
        Assert.Equal([-7m, 3m], months.Select(month => month.ClosingBalance));
        Assert.All(months, month => Assert.Null(month.IncomeCommitment));
    }

    [Fact]
    public void MonthlyCommitmentExcludesOverdueAndTransferPrincipal()
    {
        var date = new DateOnly(2026, 2, 1);
        ProjectedEntry[] entries =
        [
            new(date.AddDays(-1), -20m, "Vencida", null, true),
            new(date, -50m, "Fatura", null, true),
            new(date, 200m, "Receita", null, false, Cash: new(CashOperationKind.Income, null, null, null)),
            new(date, -104m, "Transferência", null, false, DirectPayable: 4m, Cash: new(CashOperationKind.Transfer, null, null, null)),
            new(date, 100m, "Transferência", null, false, Cash: new(CashOperationKind.Transfer, null, null, null))
        ];
        var data = new BalanceProjection(date, date, 0m, false, [], [new(date, 126m, entries)], []);
        var month = Assert.Single(ProjectionSummary.ByMonth(data));
        Assert.Equal(200m, month.Income);
        Assert.Equal(54m, month.Payables);
        Assert.Equal(.27m, month.IncomeCommitment);
        Assert.Equal(126m, month.NetChange);
        Assert.Equal(-20m, Assert.Single(data.Overdue).Amount);
    }

    [Fact]
    public void FindsFirstRecurringOrdinalAfterLeapFebruaryWithoutShiftingTheAnchor()
    {
        var schedule = new RecurringSchedule(new(2028, 1, 31), null, null, RecurrenceFrequency.Monthly, null);
        Assert.Equal(1, schedule.FirstOffsetOnOrAfter(new(2028, 2, 29)));
        var offset = schedule.FirstOffsetOnOrAfter(new(2028, 3, 1));
        Assert.Equal(2, offset);
        Assert.Equal(new DateOnly(2028, 3, 31), schedule.DateAt(offset));
    }
}
