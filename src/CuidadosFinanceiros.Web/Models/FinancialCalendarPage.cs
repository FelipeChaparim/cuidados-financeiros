using CuidadosFinanceiros.Infrastructure.Finance;

namespace CuidadosFinanceiros.Web.Models;

public sealed record CalendarPage(CatalogSpace Context, FinancialCalendar Calendar, Guid? AccountId, Guid? CategoryId, bool List);
public sealed record CalendarEventTable(CatalogSpace Context, DateOnly Today, IReadOnlyList<CalendarEvent> Items, string Label);
public sealed record ProjectionEntryLink(Guid SpaceId, ProjectedEntry Entry);
public sealed record ProjectionEntryList(Guid SpaceId, IReadOnlyList<ProjectedEntry> Entries, bool IncludeDate);
public sealed record ProjectedRecurringCharges(Guid SpaceId, IReadOnlyList<CardForecast> Charges, DateOnly? ConfirmThrough = null);

public sealed record ProjectionPage(CatalogSpace Context, BalanceProjection Projection, Guid[] Selection, int Horizon, bool Monthly,
    IReadOnlyList<ProjectionMonth> Months, IReadOnlyList<DeficitPeriod> Deficits)
{
    public DashboardChart BalanceChart => new("saldo-projetado", "Evolução do saldo previsto",
        Monthly ? "Saldo no fim de cada parte de mês coberta pelo horizonte." : "Saldo estimado ao fim de cada dia.",
        Monthly ? Months.Select(month => DashboardPage.MonthLabel(month.Month)).ToArray()
            : Projection.Days.Select(day => day.Date.ToString("dd/MM/yy")).ToArray(),
        [new("Saldo previsto", "--chart-stroke", Monthly ? Months.Select(month => month.ClosingBalance).ToArray()
            : Projection.Days.Select(day => day.Balance).ToArray())], Line: true);

    public DashboardChart CommitmentsChart => new("renda-projetada", "Receitas e compromissos previstos",
        "Receitas e obrigações de cada mês exibido. Atrasos aparecem no detalhamento de hoje.",
        Months.Select(month => DashboardPage.MonthLabel(month.Month)).ToArray(),
        [new("Receitas previstas", "--chart-stroke", Months.Select(month => month.Income).ToArray()),
         new("Compromissos", "--dashboard-chart-secondary", Months.Select(month => month.Payables).ToArray())]);
}
