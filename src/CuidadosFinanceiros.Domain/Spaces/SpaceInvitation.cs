namespace CuidadosFinanceiros.Domain.Spaces;

public sealed class SpaceInvitation
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);
    public const int EmailLength = 256;

    public Guid Id { get; private set; }
    public Guid SpaceId { get; private set; }
    public string Recipient { get; private set; } = null!;
    public string TokenHash { get; private set; } = null!;
    public string? DisplayName { get; private set; }
    public SpaceRole Role { get; private set; }
    public Guid IssuedBy { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public Guid? AcceptedBy { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }

    private SpaceInvitation() { }

    public static SpaceInvitation Issue(FinancialSpace space, Guid issuer, string recipient, string tokenHash,
        string? displayName, SpaceRole role, DateTimeOffset now)
    {
        if (space.Kind != SpaceKind.Family || !SpaceMembership.IsGuestRole(role) || issuer == Guid.Empty ||
            string.IsNullOrWhiteSpace(recipient) || recipient.Length > EmailLength || tokenHash.Length != 64 ||
            displayName?.Length > SpaceMembership.MaxDisplayName)
            throw new ArgumentException("Dados de convite inválidos.");

        return new()
        {
            Id = Guid.NewGuid(), SpaceId = space.Id, Recipient = recipient, TokenHash = tokenHash, Role = role,
            DisplayName = displayName, IssuedBy = issuer, IssuedAt = now, ExpiresAt = now.Add(Lifetime)
        };
    }

    public bool CanAccept(DateTimeOffset now) => RevokedAt == null && AcceptedAt == null && now < ExpiresAt;

    public void Accept(Guid userId, DateTimeOffset now)
    {
        if (!CanAccept(now) || userId == Guid.Empty) throw new InvalidOperationException("Convite indisponível.");
        AcceptedBy = userId;
        AcceptedAt = now;
    }

    public void Revoke(DateTimeOffset now)
    {
        if (AcceptedAt == null && RevokedAt == null) RevokedAt = now;
    }
}
