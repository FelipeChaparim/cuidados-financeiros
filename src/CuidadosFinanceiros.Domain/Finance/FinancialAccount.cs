namespace CuidadosFinanceiros.Domain.Finance;

public sealed class FinancialAccount
{
    public const int MaxInstitutionLength = 100;

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string NameKey { get; private set; } = null!;
    public AccountKind Kind { get; private set; }
    public string? Institution { get; private set; }
    public FinanceColor Color { get; private set; }
    public FinanceIcon Icon { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }

    private FinancialAccount() { }

    public static FinancialAccount Create(Guid spaceId, string name, AccountKind kind, string? institution,
        FinanceColor color, FinanceIcon icon, DateTimeOffset createdAt)
    {
        if (spaceId == Guid.Empty)
            throw new CatalogRuleException("Informe o espaço financeiro.");

        var account = new FinancialAccount { SpaceId = spaceId, Id = Guid.NewGuid(), CreatedAt = createdAt };
        account.Edit(name, kind, institution, color, icon);
        return account;
    }

    public void Edit(string name, AccountKind kind, string? institution, FinanceColor color, FinanceIcon icon)
    {
        if (ArchivedAt is not null)
            throw new CatalogRuleException("A conta está arquivada.");
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(color) || !Enum.IsDefined(icon))
            throw new CatalogRuleException("Selecione um tipo, uma cor e um ícone válidos.");

        institution = string.IsNullOrWhiteSpace(institution) ? null : institution.Trim();
        if (institution?.Length > MaxInstitutionLength)
            throw new CatalogRuleException("Informe uma instituição com até 100 caracteres.");

        Name = CatalogName.Display(name);
        NameKey = CatalogName.Key(name);
        Kind = kind;
        Institution = institution;
        Color = color;
        Icon = icon;
    }

    public void Archive(decimal currentBalance, DateTimeOffset archivedAt)
    {
        if (currentBalance != 0)
            throw new CatalogRuleException("Zere o saldo da conta antes de arquivá-la.");

        ArchivedAt ??= archivedAt;
    }
}
