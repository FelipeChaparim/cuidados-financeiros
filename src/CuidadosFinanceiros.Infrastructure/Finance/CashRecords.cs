namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class CashCommandReceipt
{
    public Guid SpaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid Key { get; private set; }
    public string Hash { get; private set; } = null!;
    public Guid OperationId { get; private set; }

    private CashCommandReceipt() { }

    internal CashCommandReceipt(Guid spaceId, Guid actorId, Guid key, string hash, Guid operationId)
    {
        SpaceId = spaceId; ActorId = actorId; Key = key; Hash = hash; OperationId = operationId;
    }
}

public sealed class CashRevision
{
    public Guid SpaceId { get; private set; }
    public Guid OperationId { get; private set; }
    public int Version { get; private set; }
    public Guid ActorId { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public string Snapshot { get; private set; } = null!;
    public string Action { get; private set; } = null!;

    private CashRevision() { }

    internal CashRevision(Guid spaceId, Guid operationId, int version, Guid actorId, DateTimeOffset now, string snapshot, string action)
    {
        SpaceId = spaceId; OperationId = operationId; Version = version; ActorId = actorId;
        RecordedAt = now; Snapshot = snapshot; Action = action;
    }
}
