using CuidadosFinanceiros.Domain.Finance;

namespace CuidadosFinanceiros.UnitTests;

public sealed class FinancialCatalogRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);

    [Fact]
    public void OpeningAtZeroPreservesHistoryWithoutAnEmptyMovement()
    {
        var account = NewAccount();
        var opening = CashOperation.Record(account, CashOperationKind.Opening, 0, null, Today, Now,
            Guid.NewGuid(), Guid.NewGuid(), new string('A', 64));

        Assert.Equal(CashOperationKind.Opening, opening.Kind);
        Assert.Equal(0, opening.Amount);
        Assert.Null(CashMovement.FromOperation(opening));
    }

    [Fact]
    public void AdjustmentPreservesTheSignedCentAmountAndRequiresAReason()
    {
        var account = NewAccount();
        var adjustment = CashOperation.Record(account, CashOperationKind.Adjustment, -14.05m, "  Conferência  ", Today, Now,
            Guid.NewGuid(), Guid.NewGuid(), new string('A', 64));
        var movement = Assert.IsType<CashMovement>(CashMovement.FromOperation(adjustment));

        Assert.Equal("Conferência", adjustment.Reason);
        Assert.Equal(-14.05m, movement.Amount);
        Assert.Equal(adjustment.Id, movement.OperationId);
        Assert.Equal(adjustment.AccountId, movement.AccountId);
        Assert.Throws<CatalogRuleException>(() => CashOperation.Record(account, CashOperationKind.Adjustment,
            0, "Motivo", Today, Now, Guid.NewGuid(), Guid.NewGuid(), "hash"));
        Assert.Throws<CatalogRuleException>(() => CashOperation.Record(account, CashOperationKind.Adjustment,
            1.001m, "Motivo", Today, Now, Guid.NewGuid(), Guid.NewGuid(), "hash"));
        Assert.Throws<CatalogRuleException>(() => CashOperation.Record(account, CashOperationKind.Adjustment,
            1m, null, Today, Now, Guid.NewGuid(), Guid.NewGuid(), "hash"));
    }

    [Fact]
    public void ArchivedAccountRetainsItsIdentityAndRejectsFinancialChanges()
    {
        var account = NewAccount();

        Assert.Throws<CatalogRuleException>(() => account.Archive(-0.01m, Now));
        Assert.Null(account.ArchivedAt);
        account.Archive(0, Now);
        account.Archive(0, Now.AddDays(1));

        Assert.Equal(Now, account.ArchivedAt);
        Assert.Equal("CONTA TESTE", account.NameKey);
        Assert.Throws<CatalogRuleException>(() => account.Edit("Alterada", AccountKind.Cash, null, FinanceColor.Green, FinanceIcon.Cash));
        Assert.Throws<CatalogRuleException>(() => CashOperation.Record(account, CashOperationKind.Adjustment,
            1m, "Motivo", Today, Now, Guid.NewGuid(), Guid.NewGuid(), "hash"));
    }

    [Fact]
    public void CategoriesEnforceSpaceTypeDepthAndArchiveOrder()
    {
        var space = Guid.NewGuid();
        var root = NewCategory(space, "Moradia");
        var child = NewCategory(space, "Condomínio", parent: root);

        Assert.Throws<CatalogRuleException>(() => NewCategory(Guid.NewGuid(), "Outra", parent: root));
        Assert.Throws<CatalogRuleException>(() => NewCategory(space, "Terceiro nível", parent: child));
        Assert.Throws<CatalogRuleException>(() => NewCategory(space, "Receita", CategoryKind.Income, root));
        Assert.Throws<CatalogRuleException>(() => NewCategory(space, "Receita", CategoryKind.Income, essential: true));
        Assert.Throws<CatalogRuleException>(() => root.Edit("Com filhos", CategoryKind.Income, null,
            FinanceColor.Green, FinanceIcon.Tag, null, hasChildren: true));
        Assert.Throws<CatalogRuleException>(() => root.Archive(true, Now));

        child.Archive(false, Now);
        root.Archive(false, Now);
        Assert.Equal(root.Id, child.ParentId);
        Assert.Throws<CatalogRuleException>(() => NewCategory(space, "Nova filha", parent: root));
    }

    [Fact]
    public void NormalizedNamesTreatCaseAndRepeatedSpacesAsTheSameName()
    {
        Assert.Equal(CatalogName.Key("  São   Paulo "), CatalogName.Key("são paulo"));
        Assert.Equal(CatalogName.Key("Cafe\u0301"), CatalogName.Key("CAFÉ"));
        Assert.NotEqual(CatalogName.Key("Café"), CatalogName.Key("Cafe"));
    }

    private static FinancialAccount NewAccount() => FinancialAccount.Create(Guid.NewGuid(), "  Conta teste  ",
        AccountKind.Checking, null, FinanceColor.Blue, FinanceIcon.Wallet, Now);

    private static FinancialCategory NewCategory(Guid space, string name, CategoryKind kind = CategoryKind.Expense,
        FinancialCategory? parent = null, bool? essential = null) =>
        FinancialCategory.Create(space, name, kind, parent, FinanceColor.Green, FinanceIcon.Tag, essential, Now);
}
