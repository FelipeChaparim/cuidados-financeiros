using CuidadosFinanceiros.Domain.Finance;
using Xunit;

namespace CuidadosFinanceiros.UnitTests;

public sealed class RecurringScheduleTests
{
    [Theory]
    [InlineData(RecurrenceFrequency.Weekly, null, 2024, 2, 7)]
    [InlineData(RecurrenceFrequency.Fortnightly, null, 2024, 2, 14)]
    [InlineData(RecurrenceFrequency.Monthly, null, 2024, 2, 29)]
    [InlineData(RecurrenceFrequency.Bimonthly, null, 2024, 3, 31)]
    [InlineData(RecurrenceFrequency.Quarterly, null, 2024, 4, 30)]
    [InlineData(RecurrenceFrequency.Semiannual, null, 2024, 7, 31)]
    [InlineData(RecurrenceFrequency.Annual, null, 2025, 1, 31)]
    [InlineData(RecurrenceFrequency.CustomDays, 3, 2024, 2, 3)]
    [InlineData(RecurrenceFrequency.CustomMonths, 3, 2024, 4, 30)]
    public void FrequenciesUseTheirOwnCalendarStep(RecurrenceFrequency frequency, int? interval, int year, int month, int day)
    {
        var schedule = new RecurringSchedule(new(2024, 1, 31), null, null, frequency, interval);
        schedule.Validate();
        Assert.Equal(new DateOnly(year, month, day), schedule.DateAt(1));
    }

    [Fact]
    public void ScheduleKeepsOriginalDayAfterFebruaryAndIncludesEndDate()
    {
        var monthly = new RecurringSchedule(new(2024, 1, 31), new(2024, 3, 31), 5, RecurrenceFrequency.Monthly, null);
        Assert.Equal(new DateOnly(2024, 3, 31), monthly.DateAt(2));
        Assert.Null(monthly.DateAt(3));
        Assert.Null((monthly with { Count = 1 }).DateAt(1));
        var annual = monthly with { Start = new(2024, 2, 29), End = null, Frequency = RecurrenceFrequency.Annual };
        Assert.Equal(new DateOnly(2025, 2, 28), annual.DateAt(1));
        Assert.Equal(new DateOnly(2028, 2, 29), annual.DateAt(4));
        Assert.Null((annual with { Count = null }).DateAt(int.MaxValue));
    }

    [Fact]
    public void RejectsMalformedFrequencyAndBounds()
    {
        var schedule = new RecurringSchedule(new(2026, 1, 20), null, null, RecurrenceFrequency.CustomDays, 0);
        Assert.Throws<CatalogRuleException>(schedule.Validate);
        Assert.Null((schedule with { Interval = int.MaxValue }).DateAt(1));
        Assert.Throws<CatalogRuleException>((schedule with { Interval = 3, End = schedule.Start.AddDays(-1) }).Validate);
        Assert.Throws<CatalogRuleException>((schedule with { Frequency = RecurrenceFrequency.Weekly, Interval = 3 }).Validate);
        Assert.Throws<CatalogRuleException>((schedule with { Interval = 3, Count = 0 }).Validate);
    }
}
