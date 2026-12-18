using CuidadosFinanceiros.Domain.Finance;

namespace CuidadosFinanceiros.UnitTests;

public sealed class CardMathTests
{
    [Theory]
    [InlineData(2026, 2, 28)]
    [InlineData(2028, 2, 29)]
    [InlineData(2026, 4, 30)]
    public void ShortMonthsUseTheirLastDayAndTheDueDateStaysAfterClosing(int year, int month, int lastDay)
    {
        var cycle = CardCycle.For(new DateOnly(year, month, 10), closeDay: 31, dueDay: 31);

        Assert.Equal(new DateOnly(year, month, lastDay), cycle.Close);
        Assert.Equal(new DateOnly(year, month + 1, DateTime.DaysInMonth(year, month + 1)), cycle.Due);
        var following = cycle.Next(31, 31);
        Assert.Equal(cycle.Close.AddDays(1), following.Start);
        Assert.Equal(cycle.Due, following.Close);
    }

    [Fact]
    public void ClosingDayBelongsToTheCurrentCycleAndVencimentoCanCrossTheYear()
    {
        var closing = CardCycle.For(new DateOnly(2026, 12, 25), 25, 7);
        var following = CardCycle.For(new DateOnly(2026, 12, 26), 25, 7);

        Assert.Equal(new DateOnly(2026, 12, 25), closing.Close);
        Assert.Equal(new DateOnly(2027, 1, 7), closing.Due);
        Assert.Equal(new DateOnly(2027, 1, 25), following.Close);
        Assert.Equal(new DateOnly(2027, 2, 7), following.Due);
    }

    [Fact]
    public void ADayAfterClosingCanStillBeInTheSameCalendarMonth()
    {
        var cycle = CardCycle.For(new DateOnly(2026, 2, 8), 12, 23);
        Assert.Equal(new DateOnly(2026, 2, 12), cycle.Close);
        Assert.Equal(new DateOnly(2026, 2, 23), cycle.Due);
    }

    [Fact]
    public void InstallmentsDistributeTheRemainderAndPreserveTheOriginalTotal()
    {
        Assert.Equal([33.34m, 33.33m, 33.33m], CardMath.Installments(100m, 3));
        Assert.Equal([1.01m, 1m], CardMath.Installments(2.01m, 2));
        Assert.Equal([29.99m], CardMath.Installments(29.99m, 1));
        Assert.Equal(FinancialAmount.Maximum, CardMath.Installments(FinancialAmount.Maximum, 120).Sum());
        Assert.Throws<CatalogRuleException>(() => CardMath.Installments(0.03m, 4));
        Assert.Throws<CatalogRuleException>(() => CardMath.Installments(1.001m, 1));
    }

    [Fact]
    public void LimitIncludesOpenObligationsAndRepresentsExcessAndCreditSeparately()
    {
        Assert.Equal(900m, CardMath.Available(1000m, 100m));
        Assert.Equal(-20m, CardMath.Available(100m, 120m));
        Assert.Equal(100m, CardMath.Available(100m, -20m));
        Assert.Equal(20m, CardMath.Credit(-20m));
        Assert.Equal(0m, CardMath.Due(-20m));
    }
}
