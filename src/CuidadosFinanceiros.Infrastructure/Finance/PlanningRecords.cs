using CuidadosFinanceiros.Domain.Finance;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class BudgetLimit
{
    private BudgetLimit() { }

    internal BudgetLimit(Guid spaceId, DateOnly month, Guid? category, int version, decimal amount, Guid actor, DateTimeOffset now)
    {
        SpaceId = spaceId; Id = Guid.NewGuid(); Month = month; CategoryId = category;
        Version = version; Amount = amount; ActorId = actor; RecordedAt = now;
    }

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public DateOnly Month { get; private set; }
    public Guid? CategoryId { get; private set; }
    public int Version { get; private set; }
    public decimal Amount { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
}

public sealed record GoalProfile(string Name, string? Description, decimal Target, DateOnly? Deadline, GoalPriority Priority)
{
    internal GoalProfile Normalize() => this with
    {
        Name = Name.Trim(), Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim()
    };
}

public sealed class FinancialGoal
{
    public const int MaxDescriptionLength = 500;
    private FinancialGoal() { }

    internal FinancialGoal(Guid space, DateTimeOffset now, GoalProfile profile)
    {
        SpaceId = space; Id = Guid.NewGuid(); CreatedAt = now;
        Apply(profile);
    }

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public decimal Target { get; private set; }
    public DateOnly? Deadline { get; private set; }
    public GoalPriority Priority { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ArchivedAt { get; internal set; }
    public int Version { get; private set; }

    internal void Edit(GoalProfile profile)
    {
        Apply(profile);
        Version++;
    }

    private void Apply(GoalProfile profile)
    {
        Name = CatalogName.Display(profile.Name);
        if (!FinancialAmount.IsValid(profile.Target) || profile.Target <= 0 || profile.Description?.Length > MaxDescriptionLength ||
            !Enum.IsDefined(profile.Priority) || profile.Deadline == default(DateOnly))
            throw new CatalogRuleException("Confira o valor objetivo, a descrição, o prazo e a prioridade.");
        Description = profile.Description;
        Target = profile.Target;
        Deadline = profile.Deadline;
        Priority = profile.Priority;
    }
}

public sealed class ReserveMovement
{
    private ReserveMovement() { }

    internal ReserveMovement(Guid space, Guid goal, Guid account, ReservationKind kind, decimal signedAmount,
        DateOnly date, DateTimeOffset now, Guid actor, Guid? operation = null)
    {
        SpaceId = space; Id = Guid.NewGuid(); GoalId = goal; AccountId = account;
        Kind = kind; Amount = signedAmount; Date = date; RecordedAt = now; ActorId = actor;
        OperationId = operation;
    }

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid GoalId { get; private set; }
    public Guid AccountId { get; private set; }
    public ReservationKind Kind { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly Date { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid? OperationId { get; private set; }
}

public sealed class PlanningReceipt
{
    private PlanningReceipt() { }

    internal PlanningReceipt(Guid space, Guid actor, Guid key, string hash, Guid result)
    {
        SpaceId = space; ActorId = actor; Key = key; Hash = hash; ResultId = result;
    }

    public Guid SpaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid Key { get; private set; }
    public string Hash { get; private set; } = null!;
    public Guid ResultId { get; private set; }
}
