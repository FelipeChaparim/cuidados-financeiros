namespace CuidadosFinanceiros.Domain.Finance;

public static class DefaultCategories
{
    public static IReadOnlyList<FinancialCategory> ForSpace(Guid spaceId, DateTimeOffset createdAt)
    {
        return
        [
            Create("Salário", CategoryKind.Income, FinanceColor.Green, FinanceIcon.Income),
            Create("Outras receitas", CategoryKind.Income, FinanceColor.Slate, FinanceIcon.Tag),
            Create("Alimentação", CategoryKind.Expense, FinanceColor.Green, FinanceIcon.Basket, true),
            Create("Moradia", CategoryKind.Expense, FinanceColor.Blue, FinanceIcon.Home, true),
            Create("Saúde", CategoryKind.Expense, FinanceColor.Rose, FinanceIcon.Health, true),
            Create("Transporte", CategoryKind.Expense, FinanceColor.Violet, FinanceIcon.Transport),
            Create("Lazer", CategoryKind.Expense, FinanceColor.Amber, FinanceIcon.Target, false)
        ];

        FinancialCategory Create(string name, CategoryKind kind, FinanceColor color, FinanceIcon icon, bool? essential = null) =>
            FinancialCategory.Create(spaceId, name, kind, null, color, icon, essential, createdAt, isPreset: true);
    }
}
