namespace CuidadosFinanceiros.Domain.Spaces;

public enum SpaceRole { Owner = 1, Editor = 2, Reader = 3 }
public enum SpacePermission { Read, Write, ManageAccess, Export }

public sealed class SpaceMembership
{
    public const int MaxDisplayName = 60;

    public Guid SpaceId { get; private set; }
    public Guid UserId { get; private set; }
    public SpaceRole Role { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset JoinedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public string? DisplayName { get; private set; }

    private SpaceMembership() { }

    public static SpaceMembership Create(FinancialSpace space, Guid userId, SpaceRole role, DateTimeOffset joinedAt, string? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(space);
        if (userId == Guid.Empty || !Enum.IsDefined(role) || displayName?.Length > MaxDisplayName)
            throw new ArgumentException("Informe usuário e papel válidos.");

        if (space.Kind == SpaceKind.Personal && (space.PersonalOwnerId != userId || role != SpaceRole.Owner))
            throw new InvalidOperationException("Um espaço pessoal só admite seu titular como proprietário.");

        return new SpaceMembership
        {
            SpaceId = space.Id,
            UserId = userId,
            Role = role,
            IsActive = true,
            JoinedAt = joinedAt,
            DisplayName = displayName
        };
    }

    public bool Allows(SpacePermission permission) => IsActive && RoleAllows(Role, permission);

    public static bool RoleAllows(SpaceRole role, SpacePermission permission) => permission switch
    {
        SpacePermission.Read or SpacePermission.Export => role is SpaceRole.Owner or SpaceRole.Editor or SpaceRole.Reader,
        SpacePermission.Write => role is SpaceRole.Owner or SpaceRole.Editor,
        SpacePermission.ManageAccess => role == SpaceRole.Owner,
        _ => false
    };

    public void Revoke(DateTimeOffset revokedAt)
    {
        if (Role == SpaceRole.Owner)
            throw new InvalidOperationException("Transfira a propriedade antes de revogar o acesso do proprietário.");

        if (!IsActive)
            return;

        IsActive = false;
        RevokedAt = revokedAt;
    }

    public void AcceptInvitation(SpaceRole role, string? displayName, DateTimeOffset acceptedAt)
    {
        if (IsActive || !IsGuestRole(role) || displayName?.Length > MaxDisplayName)
            throw new InvalidOperationException("A associação não pode ser reativada com estes dados.");
        Role = role;
        DisplayName = displayName;
        JoinedAt = acceptedAt;
        IsActive = true;
        RevokedAt = null;
    }

    public bool ChangeGuestRole(SpaceRole role)
    {
        if (!IsActive || !IsGuestRole(Role) || !IsGuestRole(role))
            throw new InvalidOperationException("O papel deve ser Editor ou Visualizador.");
        if (Role == role) return false;
        Role = role;
        return true;
    }

    public static bool IsGuestRole(SpaceRole role) => role is SpaceRole.Editor or SpaceRole.Reader;

    public void ReleaseOwnership()
    {
        if (!IsActive || Role != SpaceRole.Owner)
            throw new InvalidOperationException("Apenas o proprietário ativo pode transferir a propriedade.");
        Role = SpaceRole.Editor;
    }

    public void ReceiveOwnership()
    {
        if (!IsActive || !IsGuestRole(Role))
            throw new InvalidOperationException("A propriedade exige uma associação ativa.");
        Role = SpaceRole.Owner;
    }
}
