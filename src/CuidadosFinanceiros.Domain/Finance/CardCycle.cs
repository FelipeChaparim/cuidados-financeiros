namespace CuidadosFinanceiros.Domain.Finance;

public readonly record struct CardCycle(DateOnly Start, DateOnly Close, DateOnly Due)
{
    public static CardCycle For(DateOnly date, int closeDay, int dueDay)
    {
        if (closeDay is < 1 or > 31 || dueDay is < 1 or > 31)
            throw new CatalogRuleException("Informe dias de fechamento e vencimento entre 1 e 31.");

        var month = new DateOnly(date.Year, date.Month, 1);
        if (InMonth(month, closeDay) < date)
            month = month.AddMonths(1);
        var close = InMonth(month, closeDay);
        var due = InMonth(month, dueDay);
        if (due <= close)
            due = InMonth(month.AddMonths(1), dueDay);

        return new(InMonth(month.AddMonths(-1), closeDay).AddDays(1), close, due);
    }

    public CardCycle Next(int closeDay, int dueDay) => For(Close.AddDays(1), closeDay, dueDay);

    private static DateOnly InMonth(DateOnly month, int day) =>
        new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));
}

public static class CardMath
{
    public const int MaxInstallments = 120;

    public static IReadOnlyList<decimal> Installments(decimal total, int count)
    {
        if (!FinancialAmount.IsValid(total) || total <= 0 || count is < 1 or > MaxInstallments || total * 100 < count)
            throw new CatalogRuleException("Informe de 1 a 120 parcelas e pelo menos um centavo por parcela.");

        var cents = total * 100;
        var perInstallment = decimal.Truncate(cents / count);
        var remainder = cents % count;
        return Enumerable.Range(0, count).Select(index => (perInstallment + (index < remainder ? 1 : 0)) / 100).ToArray();
    }

    public static decimal Due(decimal statementTotal) => Math.Max(0, statementTotal);
    public static decimal Available(decimal limit, decimal exposure) => limit - Math.Max(0, exposure);
    public static decimal Credit(decimal exposure) => Math.Max(0, -exposure);
}
