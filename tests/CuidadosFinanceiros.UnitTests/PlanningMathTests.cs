using CuidadosFinanceiros.Domain.Finance;
using Xunit;

namespace CuidadosFinanceiros.UnitTests;

public sealed class PlanningMathTests
{
    [Theory]
    [InlineData(79, BudgetAlert.WithinLimit)]
    [InlineData(80, BudgetAlert.NearLimit)]
    [InlineData(99, BudgetAlert.NearLimit)]
    [InlineData(100, BudgetAlert.AtLimit)]
    [InlineData(101, BudgetAlert.Exceeded)]
    public void AlertsUseActualAndProjectedAmountsIndependently(int projected, BudgetAlert expected)
    {
        var usage = new BudgetUsage(100m, 60m, projected - 60m);
        Assert.Equal(BudgetAlert.WithinLimit, usage.Alert);
        Assert.Equal(expected, usage.ProjectedAlert);
        Assert.Equal(40m, usage.Remaining);
        Assert.Equal(100m - projected, usage.ProjectedRemaining);
        Assert.Equal(.6m, usage.UsedRatio);
    }

    [Fact]
    public void MonthlyGoalRoundsUpAndHandlesMissingAndExpiredDeadline()
    {
        DateOnly today = new(2026, 12, 15);
        Assert.Equal(33.34m, GoalMath.MonthlyRequired(125m, 25m, new(2027, 2, 1), today));
        Assert.Equal(100m, GoalMath.MonthlyRequired(125m, 25m, new(2026, 12, 1), today));
        Assert.Equal(0m, GoalMath.MonthlyRequired(125m, 130m, new(2027, 2, 1), today));
        Assert.Null(GoalMath.MonthlyRequired(125m, 25m, null, today));
        Assert.Equal(30m, GoalMath.ReleaseRequired(80m, 50m));
        Assert.Equal(80m, GoalMath.ReleaseRequired(80m, -10m));
        Assert.Equal(0m, GoalMath.ReleaseRequired(80m, 100m));
    }
}
