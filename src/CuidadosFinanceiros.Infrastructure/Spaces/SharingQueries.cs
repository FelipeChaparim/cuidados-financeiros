using System.Data;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Spaces;

public sealed record Participant(Guid Id, string Name, SpaceRole Role, bool Active, DateTimeOffset Joined, DateTimeOffset? Revoked);
public sealed record InvitationSummary(Guid Id, string Recipient, string? Name, SpaceRole Role, DateTimeOffset Expires);
public sealed record ActivityEntry(string Action, DateTimeOffset Date, string Author, string? Participant);
public sealed record SpaceSharingPage(SpaceSummary Space, IReadOnlyList<Participant> Participants, IReadOnlyList<InvitationSummary> Invitations);
public sealed record SpaceActivityPage(SpaceSummary Space, IReadOnlyList<ActivityEntry> Entries, int Page, int Pages);

public sealed class SharingQueries(ApplicationDbContext database, SpaceAccess access, TimeProvider clock)
{
    private const int PageSize = 25;

    public async Task<SpaceSharingPage?> ReadAsync(Guid actor, Guid space, CancellationToken token)
    {
        await using var snapshot = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var context = await access.FindAsync(actor, space, token);
        if (context is not { Kind: SpaceKind.Family, Role: SpaceRole.Owner }) return null;

        var members = await database.Memberships.AsNoTracking().Where(m => m.SpaceId == space)
            .OrderByDescending(m => m.IsActive).ThenBy(m => m.Role).ThenBy(m => m.JoinedAt).ThenBy(m => m.UserId).ToListAsync(token);
        var now = clock.GetUtcNow();
        var invitations = await database.Invitations.AsNoTracking().Where(i => i.SpaceId == space &&
                i.RevokedAt == null && i.AcceptedAt == null && i.ExpiresAt > now)
            .OrderByDescending(i => i.IssuedAt).ThenBy(i => i.Id)
            .Select(i => new InvitationSummary(i.Id, i.Recipient, i.DisplayName, i.Role, i.ExpiresAt)).ToListAsync(token);
        await snapshot.CommitAsync(token);
        return new(context, members.Select(m => new Participant(m.UserId, ParticipantIdentity.Label(space, m.UserId, m.DisplayName),
            m.Role, m.IsActive, m.JoinedAt, m.RevokedAt)).ToArray(),
            invitations.Select(i => i with { Recipient = Mask(i.Recipient) }).ToArray());
    }

    public async Task<SpaceActivityPage?> HistoryAsync(Guid actor, Guid space, int page, CancellationToken token)
    {
        await using var snapshot = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var context = await access.FindAsync(actor, space, token);
        if (context is null || !SpaceMembership.RoleAllows(context.Role, SpacePermission.ManageAccess)) return null;
        var query = database.SpaceAuditEvents.AsNoTracking().Where(e => e.SpaceId == space);
        var count = await query.CountAsync(token);
        var pages = Math.Max(1, (int)Math.Ceiling((decimal)count / PageSize));
        page = Math.Clamp(page, 1, pages);
        var events = await query.OrderByDescending(e => e.OccurredAt).ThenByDescending(e => e.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(token);
        var identities = await ParticipantIdentity.LabelsAsync(database, space, events.SelectMany(e =>
            IsParticipantEvent(e.Action) && e.ResourceId is { } affected ? new[] { e.ActorId, affected } : new[] { e.ActorId }), token);
        await snapshot.CommitAsync(token);
        return new(context, events.Select(e => new ActivityEntry(e.Action, e.OccurredAt, identities[e.ActorId],
            IsParticipantEvent(e.Action) && e.ResourceId is { } affected ? identities[affected] : null)).ToArray(), page, pages);
    }

    private static bool IsParticipantEvent(string action) => action.StartsWith("participante_", StringComparison.Ordinal) ||
        action.StartsWith("convite_aceito_", StringComparison.Ordinal) || action == "propriedade_transferida";

    private static string Mask(string recipient) => recipient.Length > 0 && char.IsAsciiLetterOrDigit(recipient[0])
        ? $"{recipient[0]}•••@•••" : "•••@•••";
}
