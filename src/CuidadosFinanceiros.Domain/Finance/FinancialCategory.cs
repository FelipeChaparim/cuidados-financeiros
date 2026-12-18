namespace CuidadosFinanceiros.Domain.Finance;

public sealed class FinancialCategory
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string NameKey { get; private set; } = null!;
    public CategoryKind Kind { get; private set; }
    public Guid? ParentId { get; private set; }
    public FinanceColor Color { get; private set; }
    public FinanceIcon Icon { get; private set; }
    public bool? IsEssential { get; private set; }
    public bool IsPreset { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; private set; }

    private FinancialCategory() { }

    public static FinancialCategory Create(Guid spaceId, string name, CategoryKind kind, FinancialCategory? parent,
        FinanceColor color, FinanceIcon icon, bool? isEssential, DateTimeOffset createdAt, bool isPreset = false)
    {
        if (spaceId == Guid.Empty)
            throw new CatalogRuleException("Informe o espaço financeiro.");

        var category = new FinancialCategory
            { SpaceId = spaceId, Id = Guid.NewGuid(), CreatedAt = createdAt, IsPreset = isPreset };
        category.Edit(name, kind, parent, color, icon, isEssential, hasChildren: false);
        return category;
    }

    public void Edit(string name, CategoryKind kind, FinancialCategory? parent, FinanceColor color,
        FinanceIcon icon, bool? isEssential, bool hasChildren)
    {
        if (ArchivedAt is not null)
            throw new CatalogRuleException("A categoria está arquivada.");
        if (!Enum.IsDefined(kind) || !Enum.IsDefined(color) || !Enum.IsDefined(icon))
            throw new CatalogRuleException("Selecione uma classificação, uma cor e um ícone válidos.");
        if (kind == CategoryKind.Income && isEssential.HasValue)
            throw new CatalogRuleException("Essencialidade é uma classificação de despesas.");
        if (hasChildren && (parent is not null || kind != Kind))
            throw new CatalogRuleException("Uma categoria com subcategorias deve permanecer no mesmo tipo e nível.");
        if (parent is not null && (parent.Id == Id || parent.SpaceId != SpaceId ||
            parent.ParentId is not null || parent.Kind != kind || parent.ArchivedAt is not null))
            throw new CatalogRuleException("Escolha uma categoria principal ativa do mesmo tipo e espaço.");

        Name = CatalogName.Display(name);
        NameKey = CatalogName.Key(name);
        Kind = kind;
        ParentId = parent?.Id;
        Color = color;
        Icon = icon;
        IsEssential = isEssential;
    }

    public void Archive(bool hasActiveChildren, DateTimeOffset archivedAt)
    {
        if (hasActiveChildren)
            throw new CatalogRuleException("Arquive as subcategorias ativas primeiro.");

        ArchivedAt ??= archivedAt;
    }
}
