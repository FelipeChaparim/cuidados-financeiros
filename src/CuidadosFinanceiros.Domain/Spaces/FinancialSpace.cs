namespace CuidadosFinanceiros.Domain.Spaces;

public enum SpaceKind { Personal = 1, Family = 2 }

public sealed class FinancialSpace
{
    public const int MaxNameLength = 100;

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public SpaceKind Kind { get; private set; }
    public Guid? PersonalOwnerId { get; private set; }
    public string Currency { get; private set; } = "BRL";
    public string TimeZone { get; private set; } = "America/Sao_Paulo";
    public DateTimeOffset CreatedAt { get; private set; }

    private FinancialSpace() { }

    public static FinancialSpace CreatePersonal(Guid ownerId, DateTimeOffset createdAt)
    {
        if (ownerId == Guid.Empty)
            throw new ArgumentException("Informe o titular do espaço.", nameof(ownerId));

        return new FinancialSpace
        {
            Id = Guid.NewGuid(),
            Name = "Meu espaço",
            Kind = SpaceKind.Personal,
            PersonalOwnerId = ownerId,
            CreatedAt = createdAt
        };
    }

    public static FinancialSpace CreateFamily(string name, DateTimeOffset createdAt)
    {
        var space = new FinancialSpace { Id = Guid.NewGuid(), Kind = SpaceKind.Family, CreatedAt = createdAt };
        space.Rename(name);
        return space;
    }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        name = name.Trim();
        if (name.Length > MaxNameLength)
            throw new ArgumentException("O nome do espaço pode ter até 100 caracteres.", nameof(name));

        Name = name;
    }
}
