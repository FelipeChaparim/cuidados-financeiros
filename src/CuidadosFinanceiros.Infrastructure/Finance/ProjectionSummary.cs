namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record ProjectionMonth(DateOnly Month, decimal Income, decimal Payables, decimal ClosingBalance,
    decimal MinimumBalance, decimal NetChange)
{
    public decimal? IncomeCommitment => Income > 0 ? Payables / Income : null;
}

public sealed record DeficitPeriod(DateOnly Start, DateOnly End, decimal Minimum);

public static class ProjectionSummary
{
    public static IReadOnlyList<ProjectionMonth> ByMonth(BalanceProjection projection) =>
        projection.Days.GroupBy(day => new DateOnly(day.Date.Year, day.Date.Month, 1)).Select(group =>
        {
            var entries = group.SelectMany(day => day.Entries).ToArray();
            var timely = entries.Where(entry => entry.Date >= projection.Today).ToArray();
            return new ProjectionMonth(group.Key, timely.Sum(entry => entry.ExpectedIncome),
                timely.Sum(entry => entry.Payable), group.Last().Balance, group.Min(day => day.Balance),
                entries.Sum(entry => entry.Amount));
        }).ToArray();

    public static IReadOnlyList<DeficitPeriod> Deficits(IReadOnlyList<ProjectionDay> days)
    {
        var periods = new List<DeficitPeriod>();
        DeficitPeriod? current = null;
        foreach (var day in days)
        {
            if (day.Balance < 0)
                current = current is null ? new(day.Date, day.Date, day.Balance)
                    : current with { End = day.Date, Minimum = Math.Min(current.Minimum, day.Balance) };
            else if (current is not null)
            {
                periods.Add(current);
                current = null;
            }
        }
        if (current is not null) periods.Add(current);
        return periods;
    }
}
