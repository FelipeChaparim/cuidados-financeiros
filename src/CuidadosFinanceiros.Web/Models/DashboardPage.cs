using System.Globalization;
using CuidadosFinanceiros.Infrastructure.Finance;

namespace CuidadosFinanceiros.Web.Models;

public sealed record DashboardSeries(string Label, string Color, decimal[] Values);
public sealed record DashboardChart(string Id, string Title, string Description, string[] Labels,
    DashboardSeries[] Series, bool Line = false, bool Horizontal = false, bool Stacked = false, bool Percent = false);

public sealed record DashboardPage(CatalogSpace Context, FinancialDashboard Data)
{
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");
    public static string MonthLabel(DateOnly date) => date.ToString("MMM/yy", Brazilian);
    public string SelectedLabel => Data.Month.ToString("MMMM 'de' yyyy", Brazilian);

    public DashboardChart CashChart => new("caixa-diario", "Evolução do saldo", "Caixa realizado ao fim de cada dia.",
        Data.CashTrend.Select(day => day.Date.ToString("dd/MM", Brazilian)).ToArray(),
        [new("Saldo realizado", "--chart-stroke", Data.CashTrend.Select(day => day.Balance).ToArray())], Line: true);

    public DashboardChart ComparisonChart => new("receitas-despesas", "Receitas versus despesas", $"Valores líquidos em {SelectedLabel}.",
        ["Receitas", "Despesas"], [new("Valor por competência", "--chart-stroke", [Data.Selected.Income, Data.Selected.Expense])]);

    public DashboardChart CategoriesChart
    {
        get
        {
            var categories = Data.Expenses.Count <= 8 ? Data.Expenses : Data.Expenses.Take(7)
                .Append(new CategoryExpense("Demais categorias", Data.Expenses.Skip(7).Sum(item => item.Amount))).ToArray();
            return new("despesas-categoria", "Despesas por categoria", "Valor líquido por categoria principal no mês.",
                categories.Select(category => category.Name).ToArray(),
                [new("Despesas líquidas", "--chart-stroke", categories.Select(category => category.Amount).ToArray())],
                Horizontal: true);
        }
    }

    public DashboardChart ExpenseChart => new("gastos-mensais", "Evolução mensal dos gastos", "Despesas líquidas dos meses até o período selecionado.",
        Data.Results.Select(row => MonthLabel(row.Month)).ToArray(),
        [new("Despesas líquidas", "--chart-stroke", Data.Results.Select(row => row.Expense).ToArray())]);

    public DashboardChart CommitmentsChart => new("comprometimento-mensal", "Comprometimento dos próximos meses",
        "Saídas previstas no horizonte da projeção. Valores vencidos entram no mês atual.",
        Data.FuturePayables.Select(row => MonthLabel(row.Month)).ToArray(),
        [new("Despesas e tarifas", "--chart-stroke", Data.FuturePayables.Select(row => row.Direct).ToArray()),
         new("Faturas estimadas", "--dashboard-chart-secondary", Data.FuturePayables.Select(row => row.Invoices).ToArray())],
        Stacked: true);
}
