namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class CardCommand
{
    public Guid SpaceId { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid Key { get; private set; }
    public string Hash { get; private set; } = null!;
    public Guid ResultId { get; private set; }

    private CardCommand() { }

    internal CardCommand(Guid spaceId, Guid actorId, Guid key, string hash, Guid resultId)
    {
        SpaceId = spaceId; ActorId = actorId; Key = key; Hash = hash; ResultId = resultId;
    }
}
