using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;

namespace CuidadosFinanceiros.Web.Models;

public sealed class BudgetForm
{
    [Required] public string Month { get; set; } = "";
    [Display(Name = "Categoria ou orçamento geral")] public Guid? CategoryId { get; set; }
    [Required(ErrorMessage = "Informe um limite."), Display(Name = "Limite mensal (R$)")]
    public string Amount { get; set; } = "";
    public int Version { get; set; }
    public Guid RequestKey { get; set; }
}

public sealed class GoalForm
{
    [Required(ErrorMessage = "Informe o nome."), StringLength(CatalogName.MaxLength), Display(Name = "Nome")]
    public string Name { get; set; } = "";
    [StringLength(FinancialGoal.MaxDescriptionLength), Display(Name = "Descrição opcional")]
    public string? Description { get; set; }
    [Required(ErrorMessage = "Informe o valor objetivo."), Display(Name = "Valor objetivo (R$)")]
    public string Amount { get; set; } = "";
    [Display(Name = "Prazo opcional")] public DateOnly? Deadline { get; set; }
    [Display(Name = "Prioridade")] public GoalPriority Priority { get; set; } = GoalPriority.Normal;
    public int Version { get; set; }
    public Guid RequestKey { get; set; }
}

public sealed class ReserveForm
{
    [Required(ErrorMessage = "Selecione uma conta."), Display(Name = "Conta ou carteira")]
    public Guid? AccountId { get; set; }
    [Required(ErrorMessage = "Informe o valor."), Display(Name = "Valor (R$)")]
    public string Amount { get; set; } = "";
    public Guid RequestKey { get; set; }
}

public sealed record BudgetsPage(CatalogSpace Context, BudgetMonth Data);
public sealed record BudgetEditor(CatalogSpace Context, BudgetMonth Data, BudgetForm Form);
public sealed record GoalsPage(CatalogSpace Context, IReadOnlyList<GoalOverview> Items, DateOnly Today);
public sealed record GoalPage(CatalogSpace Context, GoalDetails Details);
public sealed record GoalEditor(CatalogSpace Context, Guid? Id, GoalForm Form);
public sealed record ReserveOption(Guid Id, string Label, decimal Available);
public sealed record ReserveEditor(CatalogSpace Context, FinancialGoal Goal, string ActionKey, ReserveForm Form,
    IReadOnlyList<ReserveOption> Accounts);

public static class PlanningUi
{
    private static readonly CultureInfo Brazilian = CultureInfo.GetCultureInfo("pt-BR");

    public static bool TryMonth(string? value, out DateOnly month) =>
        DateOnly.TryParseExact(value + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out month) &&
        BudgetService.ValidMonth(month);
    public static string MonthInput(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public static string MoneyInput(decimal value) => value.ToString("0.00", Brazilian);
    public static string Percent(decimal value) => value.ToString("P1", Brazilian);

    public static ProgressDisplay BudgetProgress(BudgetItem item)
    {
        var usage = item.Usage;
        var text = usage.Alert != BudgetAlert.WithinLimit ? usage.Alert switch
        {
            BudgetAlert.Exceeded => "Limite excedido no realizado",
            BudgetAlert.AtLimit => "Limite atingido no realizado",
            _ => "Próximo do limite no realizado"
        } : "Dentro do limite no realizado";
        if (usage.Committed > 0)
        {
            var projection = usage.ProjectedAlert switch
            {
                BudgetAlert.Exceeded => "a previsão excede o limite",
                BudgetAlert.AtLimit => "a previsão atinge o limite",
                BudgetAlert.NearLimit => "a previsão se aproxima do limite",
                _ => "a previsão cabe no limite"
            };
            text += $" · {projection}";
        }
        var status = usage.ProjectedAlert;
        return new(item.Name, $"{Percent(usage.ProjectedRatio)} previsto", text, BarValue(usage.ProjectedRatio),
            status == BudgetAlert.Exceeded ? "negative" : status == BudgetAlert.WithinLimit ? "positive" : "warning");
    }

    public static ProgressDisplay GoalProgress(GoalOverview item) =>
        new(item.Goal.Name, Percent(item.Ratio),
            $"{FinanceUi.Currency(item.Saved)} reservados de {FinanceUi.Currency(item.Goal.Target)}",
            BarValue(item.Ratio));

    private static int BarValue(decimal ratio) => (int)decimal.Truncate(Math.Clamp(ratio, 0, 1) * 100);
}
