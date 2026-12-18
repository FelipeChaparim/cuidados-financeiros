using System.ComponentModel.DataAnnotations;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Spaces;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public enum AccountingBasis
{
    [Display(Name = "Competência")] Competence = 1,
    [Display(Name = "Caixa")] Cash
}
public enum ReportScenario
{
    [Display(Name = "Realizado")] Actual,
    [Display(Name = "Previsão em aberto")] Pending,
    [Display(Name = "Previsão original")] Original,
    [Display(Name = "Cancelado")] Cancelled
}
public enum ReportDirection { None, Income, Expense }

public sealed record ReportFilter(DateOnly? From = null, DateOnly? To = null, AccountingBasis Basis = AccountingBasis.Competence,
    Guid? AccountId = null, Guid? CardId = null, Guid? CategoryId = null, CashStatus? Status = null, CashOperationKind? Kind = null);
public sealed record ReportCard(Guid Id, string Name);
public sealed record ReportOptions(IReadOnlyList<MovementAccount> Accounts, IReadOnlyList<ReportCard> Cards,
    IReadOnlyList<CategorySummary> Categories);

public sealed record ReportFact(DateOnly Date, string Description, ReportScenario Scenario, CashOperationKind Kind,
    Guid? AccountId, Guid? CardId, Guid? CategoryId, ReportDirection Direction, decimal Amount, bool? Fixed = null)
{
    public decimal Income => Direction == ReportDirection.Income ? Amount : 0m;
    public decimal Expense => Direction == ReportDirection.Expense ? -Amount : 0m;
    public bool Planned => Scenario is ReportScenario.Pending or ReportScenario.Original;
}
public sealed record ReportInstallment(Guid CardId, Guid? AccountId, Guid CategoryId, string Description, DateOnly PurchaseDate,
    DateOnly Due, int Number, int Count, decimal Amount, bool Cancelled, bool Paid);
public sealed record ReportTotals(decimal Income, decimal Expense, decimal PlannedIncome, decimal PlannedExpense, decimal CashFlow)
{
    public decimal Net => Income - Expense;
    public decimal? SavingsRate => Income > 0m ? Net / Income : null;
    public decimal? IncomeCommitment => Income > 0m ? Expense / Income : null;
    public static ReportTotals Of(IEnumerable<ReportFact> facts, AccountingBasis basis)
    {
        var income = 0m;
        var expense = 0m;
        var plannedIncome = 0m;
        var plannedExpense = 0m;
        var cashFlow = 0m;
        foreach (var item in facts)
        {
            if (item.Scenario == ReportScenario.Actual)
            {
                income += item.Income;
                expense += item.Expense;
                if (basis == AccountingBasis.Cash) cashFlow += item.Amount;
            }
            else if (item.Planned)
            {
                plannedIncome += item.Income;
                plannedExpense += item.Expense;
            }
        }
        return new(income, expense, plannedIncome, plannedExpense, cashFlow);
    }
}
public sealed record ReportPeriod(DateOnly Period, ReportTotals Totals, decimal? Budget = null);
public sealed record ReportBreakdown(string Label, decimal Actual, decimal Planned);
public sealed record ReportDimension(string Label, IReadOnlyList<ReportBreakdown> Rows);
public sealed record ReportPosition(DateOnly Date, decimal Cash, decimal CardDebt)
{
    public decimal NetWorth => Cash - CardDebt;
}
public sealed record FinancialReport(SpaceSummary Space, DateOnly Today, ReportFilter Filter, ReportOptions Options,
    ReportTotals Totals, IReadOnlyList<ReportPeriod> Months, IReadOnlyList<ReportPeriod> Years,
    IReadOnlyList<ReportDimension> Expenses, IReadOnlyList<ReportPosition> Positions,
    IReadOnlyList<ReportFact> Facts, IReadOnlyList<ReportInstallment> Installments, bool ProcessingPending);
