using System.ComponentModel.DataAnnotations;

namespace CuidadosFinanceiros.Domain.Finance;

public enum BudgetAlert { WithinLimit, NearLimit, AtLimit, Exceeded }

public readonly record struct BudgetUsage(decimal Limit, decimal Realized, decimal Committed)
{
    public decimal Projected => Realized + Committed;
    public decimal Remaining => Limit - Realized;
    public decimal ProjectedRemaining => Limit - Projected;
    public decimal UsedRatio => Realized / Limit;
    public decimal ProjectedRatio => Projected / Limit;
    public BudgetAlert Alert => Classify(UsedRatio);
    public BudgetAlert ProjectedAlert => Classify(ProjectedRatio);

    private static BudgetAlert Classify(decimal ratio) => ratio switch
    {
        > 1m => BudgetAlert.Exceeded,
        1m => BudgetAlert.AtLimit,
        >= .8m => BudgetAlert.NearLimit,
        _ => BudgetAlert.WithinLimit
    };
}

public enum GoalPriority
{
    [Display(Name = "Baixa")] Low = 1,
    [Display(Name = "Normal")] Normal,
    [Display(Name = "Alta")] High
}

public enum ReservationKind
{
    [Display(Name = "Contribuição")] Contribution = 1,
    [Display(Name = "Retirada")] Withdrawal,
    [Display(Name = "Liberação automática pelo caixa")] CashRelease
}

public static class GoalMath
{
    public static decimal? MonthlyRequired(decimal target, decimal saved, DateOnly? deadline, DateOnly today)
    {
        if (deadline is not { } date) return null;
        var months = Math.Max(1, (date.Year - today.Year) * 12 + date.Month - today.Month + 1);
        return decimal.Ceiling(Math.Max(target - saved, 0m) * 100m / months) / 100m;
    }

    public static decimal ReleaseRequired(decimal reserved, decimal cashAfterPosting) =>
        Math.Max(0m, reserved - Math.Max(0m, cashAfterPosting));
}
