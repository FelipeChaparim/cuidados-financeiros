using CuidadosFinanceiros.Domain.Finance;

namespace CuidadosFinanceiros.UnitTests;

public sealed class CashPostingTests
{
    private static readonly DateOnly Day = new(2026, 2, 2);
    private static readonly DateTimeOffset Now = Day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    private readonly Guid account = Guid.NewGuid();
    private readonly Guid space = Guid.NewGuid();
    private readonly Guid actor = Guid.NewGuid();

    [Fact]
    public void PendingAndCancelledNeverPostAndConfirmationKeepsTheOriginalForecast()
    {
        var entry = new CashEntry(CashOperationKind.Expense, account, null, Guid.NewGuid(), "Compra", 32.15m, 0, Day, Day, null);
        var pending = New(entry, CashStatus.Pending);
        Assert.Empty(CashPosting.Calculate(pending));
        pending.EditPending(entry with { Amount = 31.50m, DueDate = Day.AddDays(1) });
        pending.Confirm(30.20m, Day.AddDays(1));
        Assert.Equal(32.15m, pending.OriginalExpectedAmount);
        Assert.Equal(Day, pending.OriginalDueDate);
        Assert.Equal(-30.20m, Assert.Single(CashPosting.Calculate(pending)).Amount);
        Assert.Throws<CatalogRuleException>(() => pending.Confirm(30.20m, Day));
        Assert.Throws<CatalogRuleException>(pending.Cancel);

        var cancelled = New(entry, CashStatus.Pending);
        cancelled.Cancel();
        Assert.Empty(CashPosting.Calculate(cancelled));
    }

    [Fact]
    public void TransferUsesBalancedPrincipalAndAnIndependentFeeAndReversesEveryLeg()
    {
        var target = Guid.NewGuid();
        var entry = new CashEntry(CashOperationKind.Transfer, account, target, Guid.NewGuid(), "Entre contas", 80.15m, 2.30m, Day, null, null);
        var operation = New(entry, CashStatus.Realized);
        var lines = CashPosting.Calculate(operation);
        Assert.Equal((account, -80.15m), (lines[0].AccountId, lines[0].Amount));
        Assert.Equal((target, 80.15m), (lines[1].AccountId, lines[1].Amount));
        Assert.Equal(-2.30m, lines.Sum(line => line.Amount));

        var reversal = operation.Reverse(80.15m, Day, "Erro", CashRelation.Correction, Now, actor, Guid.NewGuid(), "hash");
        Assert.Equal(lines.Select(line => -line.Amount), CashPosting.Invert(reversal, lines).Select(line => line.Amount));
        Assert.Throws<CatalogRuleException>(() => New(entry with { DestinationId = account }, CashStatus.Realized));
    }

    [Fact]
    public void IncomeAndExpenseUseOppositeSignsAndPartialReimbursementUsesItsOwnMagnitude()
    {
        var entry = new CashEntry(CashOperationKind.Income, account, null, Guid.NewGuid(), "Registro", 41.27m, 0, Day, null, null);
        var income = New(entry, CashStatus.Realized);
        var expense = New(entry with { Kind = CashOperationKind.Expense }, CashStatus.Realized);
        Assert.Equal(41.27m, Assert.Single(CashPosting.Calculate(income)).Amount);
        Assert.Equal(-41.27m, Assert.Single(CashPosting.Calculate(expense)).Amount);
        var reversal = expense.Reverse(10.05m, Day, "Devolução parcial", CashRelation.Refund, Now, actor, Guid.NewGuid(), "hash");
        Assert.Equal(10.05m, Assert.Single(CashPosting.Invert(reversal, CashPosting.Calculate(expense))).Amount);
    }

    private CashOperation New(CashEntry entry, CashStatus status) =>
        CashOperation.Create(space, entry, status, status == CashStatus.Realized ? Day : null, Now, actor, Guid.NewGuid(), "hash");
}
