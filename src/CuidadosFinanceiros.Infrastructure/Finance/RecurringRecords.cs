using CuidadosFinanceiros.Domain.Finance;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record RecurrenceInput(RecurrenceKind Kind, bool Subscription, string Description, decimal Amount,
    Guid CategoryId, Guid? AccountId, Guid? CardId, RecurringSchedule Schedule)
{
    internal RecurrenceInput Normalize() => this with { Description = Description.Trim() };

    internal void Validate()
    {
        Schedule.Validate();
        if (!Enum.IsDefined(Kind) || (Kind == RecurrenceKind.Card
                ? AccountId != null || CardId is null
                : CardId != null || AccountId is null) ||
            (Kind == RecurrenceKind.Income && Subscription) ||
            Description.Length is 0 or > CashOperation.MaxDescriptionLength ||
            !FinancialAmount.IsValid(Amount) || Amount <= 0)
            throw new CatalogRuleException("Confira o tipo, a conta ou cartão, a descrição e o valor positivo em centavos.");
    }
}

public sealed class RecurringSeries
{
    private RecurringSeries() { }

    internal RecurringSeries(Guid spaceId, Guid id, Guid actor, RecurrenceKind kind, string hash)
    {
        SpaceId = spaceId;
        Id = id;
        ActorId = actor;
        Kind = kind;
        RequestHash = hash;
    }

    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public RecurrenceKind Kind { get; private set; }
    public string RequestHash { get; private set; } = null!;
    public RecurrenceState State { get; internal set; } = RecurrenceState.Active;
    public int NextOrdinal { get; internal set; }
    public DateOnly? NextDate { get; internal set; }
    public DateOnly? StoppedFrom { get; internal set; }
    public DateTimeOffset? LastProcessedAt { get; internal set; }
    public int Version { get; internal set; }
}

public sealed class RecurrenceRevision
{
    private RecurrenceRevision() { }

    internal RecurrenceRevision(RecurringSeries series, Guid actor, int from, RecurrenceInput input)
    {
        SpaceId = series.SpaceId;
        SeriesId = series.Id;
        Id = Guid.NewGuid();
        ActorId = actor;
        FromOrdinal = from;
        Subscription = input.Subscription;
        Description = input.Description;
        Amount = input.Amount;
        CategoryId = input.CategoryId;
        AccountId = input.AccountId;
        CardId = input.CardId;
        Start = input.Schedule.Start;
        End = input.Schedule.End;
        Count = input.Schedule.Count;
        Frequency = input.Schedule.Frequency;
        Interval = input.Schedule.Interval;
        AnchorDay = input.Schedule.AnchorDay;
    }

    public Guid SpaceId { get; private set; }
    public Guid SeriesId { get; private set; }
    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public int FromOrdinal { get; private set; }
    public int? RestatedAtVersion { get; internal set; }
    public bool Subscription { get; private set; }
    public string Description { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public Guid CategoryId { get; private set; }
    public Guid? AccountId { get; private set; }
    public Guid? CardId { get; private set; }
    public DateOnly Start { get; private set; }
    public DateOnly? End { get; private set; }
    public int? Count { get; private set; }
    public RecurrenceFrequency Frequency { get; private set; }
    public int? Interval { get; private set; }
    public int? AnchorDay { get; private set; }

    public RecurringSchedule Schedule() => new(Start, End, Count, Frequency, Interval, AnchorDay);
}

public sealed class RecurrenceOccurrence
{
    private RecurrenceOccurrence() { }

    internal RecurrenceOccurrence(RecurringSeries series, int ordinal)
    {
        SpaceId = series.SpaceId;
        SeriesId = series.Id;
        Ordinal = ordinal;
    }

    public Guid SpaceId { get; private set; }
    public Guid SeriesId { get; private set; }
    public int Ordinal { get; private set; }
    public Guid RevisionId { get; internal set; }
    public DateOnly ScheduledDate { get; internal set; }
    public DateOnly ExpectedDate { get; internal set; }
    public decimal Amount { get; internal set; }
    public bool Suppressed { get; internal set; }
    public bool Manual { get; internal set; }
    public bool Skipped { get; internal set; }
    public Guid? CashId { get; internal set; }
    public int? CashVersion { get; internal set; }
    public Guid? PurchaseId { get; internal set; }
    public int Version { get; internal set; }
}
