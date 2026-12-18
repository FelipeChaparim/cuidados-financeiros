namespace CuidadosFinanceiros.Infrastructure.Persistence;

public sealed class SpaceAuditEvent
{
    public Guid Id { get; private set; }
    public Guid SpaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public string Action { get; private set; } = null!;
    public Guid? ResourceId { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private SpaceAuditEvent() { }

    internal static SpaceAuditEvent Record(Guid spaceId, Guid actorId, string action, DateTimeOffset occurredAt, Guid? resourceId = null) =>
        new() { Id = Guid.NewGuid(), SpaceId = spaceId, ActorId = actorId, Action = action, OccurredAt = occurredAt, ResourceId = resourceId };
}
