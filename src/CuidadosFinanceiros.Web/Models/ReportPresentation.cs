using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.AspNetCore.Mvc;

namespace CuidadosFinanceiros.Web.Models;

public sealed class ReportSearch
{
    [FromQuery(Name = "de")] public DateOnly? From { get; set; }
    [FromQuery(Name = "ate")] public DateOnly? To { get; set; }
    [FromQuery(Name = "regime")] public AccountingBasis Basis { get; set; } = AccountingBasis.Competence;
    [FromQuery(Name = "conta")] public Guid? AccountId { get; set; }
    [FromQuery(Name = "cartao")] public Guid? CardId { get; set; }
    [FromQuery(Name = "categoria")] public Guid? CategoryId { get; set; }
    [FromQuery(Name = "situacao")] public CashStatus? Status { get; set; }
    [FromQuery(Name = "tipo")] public CashOperationKind? Kind { get; set; }

    public ReportFilter Filter() => new(From, To, Basis, AccountId, CardId, CategoryId, Status, Kind);
}

public enum ReportExportSection
{
    [Display(Name = "Lançamentos")] Entries = 1,
    [Display(Name = "Comparativo mensal")] Monthly,
    [Display(Name = "Comparativo anual")] Annual,
    [Display(Name = "Despesas por dimensão")] Expenses,
    [Display(Name = "Evolução patrimonial")] Positions,
    [Display(Name = "Parcelamentos")] Installments,
    [Display(Name = "Critérios e filtros")] Criteria
}

public sealed class ReportLabels(ReportOptions options)
{
    private readonly Dictionary<Guid, string> accounts = options.Accounts.ToDictionary(a => a.Id, a => a.Name);
    private readonly Dictionary<Guid, string> cards = options.Cards.ToDictionary(c => c.Id, c => c.Name);
    private readonly Dictionary<Guid, CategorySummary> categories = options.Categories.ToDictionary(c => c.Id);

    public string Account(Guid? id) => id is { } value ? accounts[value] : "—";
    public string Card(Guid? id) => id is { } value ? cards[value] : "—";
    public string Category(Guid? id) => id is not { } value ? "—" : categories[value].ParentId is { } parent
        ? $"{categories[parent].Name} / {categories[value].Name}" : categories[value].Name;
}

public sealed record ReportPeriodTable(string Title, IReadOnlyList<ReportPeriod> Rows, bool Annual, bool Cash);
public sealed record ReportPager(ReportPage Report, bool Installments, string Anchor);

public sealed record ReportPage(CatalogSpace Context, FinancialReport Data, int Page, int InstallmentPage)
{
    public const int PageSize = 25;
    public ReportLabels Labels { get; } = new(Data.Options);

    public string? Url(IUrlHelper url, string action, int? page = null, int? installmentPage = null) => url.Action(action,
        new { spaceId = Context.Id, de = Data.Filter.From!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ate = Data.Filter.To!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), regime = (int)Data.Filter.Basis,
            conta = Data.Filter.AccountId, cartao = Data.Filter.CardId, categoria = Data.Filter.CategoryId,
            situacao = (int?)Data.Filter.Status, tipo = (int?)Data.Filter.Kind, pagina = page, parcelasPagina = installmentPage });

    public DashboardChart? ResultsChart => Data.Months.Count == 0 ? null :
        new("relatorio-resultado", "Receitas e despesas por mês", "Valores líquidos realizados no regime selecionado.",
            Data.Months.Select(m => DashboardPage.MonthLabel(m.Period)).ToArray(),
            [new("Receitas", "--chart-stroke", Data.Months.Select(m => m.Totals.Income).ToArray()),
             new("Despesas", "--dashboard-chart-secondary", Data.Months.Select(m => m.Totals.Expense).ToArray())]);

    public DashboardChart? AssetsChart => Data.Positions.Count == 0 ? null :
        new("relatorio-patrimonio", "Evolução patrimonial financeira", "Caixa realizado menos a posição líquida de cartões.",
            Data.Positions.Select(position => DashboardPage.MonthLabel(position.Date)).ToArray(),
            [new("Patrimônio financeiro", "--chart-stroke", Data.Positions.Select(position => position.NetWorth).ToArray())], Line: true);

    public DashboardChart? PlannedChart => Data.Months.Count == 0 ? null :
        new("relatorio-previsto", "Despesas previstas e realizadas", "Previsões originais e em aberto do período selecionado.",
            Data.Months.Select(m => DashboardPage.MonthLabel(m.Period)).ToArray(),
            [new("Previstas", "--dashboard-chart-secondary", Data.Months.Select(m => m.Totals.PlannedExpense).ToArray()),
             new("Realizadas", "--chart-stroke", Data.Months.Select(m => m.Totals.Expense).ToArray())]);

    public DashboardChart? CategoriesChart
    {
        get
        {
            var roots = Data.Expenses.First().Rows.Where(row => row.Actual != 0).Take(8).ToArray();
            return roots.Length == 0 ? null : new("relatorio-categorias", "Despesas por categoria",
                "Até oito categorias com maior movimentação líquida realizada.",
                roots.Select(row => row.Label).ToArray(),
                [new("Despesas líquidas", "--chart-stroke", roots.Select(row => row.Actual).ToArray())], Horizontal: true);
        }
    }

    public DashboardChart? SavingsChart
    {
        get
        {
            var periods = Data.Months.Where(month => month.Totals.SavingsRate.HasValue).ToArray();
            return periods.Length == 0 ? null : new("relatorio-economia", "Evolução da capacidade de economia",
                "Resultado como proporção da receita. O gráfico inclui meses com receita líquida positiva.",
                periods.Select(month => DashboardPage.MonthLabel(month.Period)).ToArray(),
                [new("Taxa de economia", "--chart-stroke", periods.Select(month => month.Totals.SavingsRate!.Value).ToArray())],
                Line: true, Percent: true);
        }
    }
}
