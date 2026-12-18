using System.ComponentModel.DataAnnotations;

namespace CuidadosFinanceiros.Domain.Finance;

public enum RecurrenceFrequency
{
    [Display(Name = "Semanal")] Weekly = 1,
    [Display(Name = "Quinzenal")] Fortnightly,
    [Display(Name = "Mensal")] Monthly,
    [Display(Name = "Bimestral")] Bimonthly,
    [Display(Name = "Trimestral")] Quarterly,
    [Display(Name = "Semestral")] Semiannual,
    [Display(Name = "Anual")] Annual,
    [Display(Name = "Intervalo em dias")] CustomDays,
    [Display(Name = "Intervalo em meses")] CustomMonths
}

public enum RecurrenceKind
{
    [Display(Name = "Receita em conta")] Income = 1,
    [Display(Name = "Despesa em conta")] Expense,
    [Display(Name = "Despesa em cartão")] Card
}

public enum RecurrenceState
{
    [Display(Name = "Ativa")] Active = 1,
    [Display(Name = "Pausada")] Paused,
    [Display(Name = "Encerrada")] Cancelled
}

public sealed record RecurringSchedule(DateOnly Start, DateOnly? End, int? Count,
    RecurrenceFrequency Frequency, int? Interval, int? AnchorDay = null)
{
    public void Validate()
    {
        if (Start == default || End < Start || Count is <= 0 || AnchorDay is < 1 or > 31 ||
            !Enum.IsDefined(Frequency))
            throw new CatalogRuleException("Confira a data inicial, o término, a frequência e o total de ocorrências.");
        if (Frequency is RecurrenceFrequency.CustomDays or RecurrenceFrequency.CustomMonths)
        {
            if (Interval is null or < 1)
                throw new CatalogRuleException("Informe um intervalo personalizado positivo.");
        }
        else if (Interval is not null)
            throw new CatalogRuleException("Informe o intervalo somente para frequência personalizada.");
    }

    public DateOnly? DateAt(int offset)
    {
        if (offset < 0 || offset >= Count)
            return null;
        var days = Frequency switch
        {
            RecurrenceFrequency.Weekly => 7,
            RecurrenceFrequency.Fortnightly => 14,
            RecurrenceFrequency.CustomDays => Interval!.Value,
            _ => 0
        };
        var months = Frequency switch
        {
            RecurrenceFrequency.Monthly => 1,
            RecurrenceFrequency.Bimonthly => 2,
            RecurrenceFrequency.Quarterly => 3,
            RecurrenceFrequency.Semiannual => 6,
            RecurrenceFrequency.Annual => 12,
            RecurrenceFrequency.CustomMonths => Interval!.Value,
            _ => 0
        };
        if ((long)days * offset > DateOnly.MaxValue.DayNumber - Start.DayNumber ||
            (long)months * offset > (9999 - Start.Year) * 12 + 12 - Start.Month)
            return null;
        var date = days > 0 ? Start.AddDays(days * offset) : Start.AddMonths(months * offset);
        if (months > 0 && offset > 0 && AnchorDay is { } day)
            date = new(date.Year, date.Month, Math.Min(day, DateTime.DaysInMonth(date.Year, date.Month)));
        return date <= End || End is null ? date : null;
    }

    public int FirstOffsetOnOrAfter(DateOnly date)
    {
        var low = 0;
        var high = Math.Max(0, date.DayNumber - Start.DayNumber);
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (DateAt(middle) < date) low = middle + 1;
            else high = middle;
        }
        return low;
    }
}
