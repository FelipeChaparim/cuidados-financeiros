using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Spaces;

public sealed record SpaceSummary(Guid Id, string Name, SpaceKind Kind, SpaceRole Role, string TimeZone);
public sealed record FamilyGuestScope(Guid OwnerId);
public enum SpaceUpdate { Updated, Missing, Forbidden }

public sealed class SpaceAccess(ApplicationDbContext database, TimeProvider clock, FamilyGuestScope? guestScope = null)
{
    public Task<bool> IsFamilyGuestAsync(Guid userId, CancellationToken token) =>
        guestScope is null ? Task.FromResult(false) : Summaries(userId).AnyAsync(token);

    public Task<List<SpaceSummary>> ListAsync(Guid userId, CancellationToken cancellationToken) =>
        Summaries(userId).ToListAsync(cancellationToken);

    public Task<SpaceSummary?> FindAsync(Guid userId, Guid spaceId, CancellationToken cancellationToken) =>
        Summaries(userId, spaceId).SingleOrDefaultAsync(cancellationToken);

    public async Task<SpaceUpdate> RenameAsync(Guid userId, Guid spaceId, string name, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var (space, canWrite) = await LockForWriteAsync(userId, spaceId, cancellationToken, SpacePermission.ManageAccess);
        if (space is null)
            return SpaceUpdate.Missing;
        if (!canWrite)
            return SpaceUpdate.Forbidden;

        if (space.Name != name.Trim())
        {
            space.Rename(name);
            database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space.Id, userId, "espaco_renomeado", clock.GetUtcNow()));
            await database.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return SpaceUpdate.Updated;
    }

    internal async Task<(FinancialSpace? Space, bool CanWrite)> LockForWriteAsync(Guid userId, Guid spaceId,
        CancellationToken cancellationToken, SpacePermission permission = SpacePermission.Write)
    {
        if (database.Database.CurrentTransaction is null)
            throw new InvalidOperationException("A autorização de escrita exige uma transação ativa.");

        var visible = await FindAsync(userId, spaceId, cancellationToken);
        if (visible is null)
            return (null, false);

        if (!SpaceMembership.RoleAllows(visible.Role, permission))
            return (await VisibleSpaces(userId).AsNoTracking().SingleOrDefaultAsync(space => space.Id == spaceId, cancellationToken), false);

        // Financial writes, sharing commands and workers serialize on the space.
        var locked = await LockSpaceAsync(spaceId, cancellationToken);
        var current = locked is null ? null : await FindAsync(userId, spaceId, cancellationToken);
        return current is null ? (null, false) : (locked, SpaceMembership.RoleAllows(current.Role, permission));
    }

    internal Task<FinancialSpace?> LockSpaceAsync(Guid spaceId, CancellationToken token) =>
        database.FinancialSpaces.FromSqlInterpolated($"""
            SELECT * FROM espaco_financeiro WHERE id = {spaceId} FOR UPDATE
            """).SingleOrDefaultAsync(token);

    private IQueryable<FinancialSpace> VisibleSpaces(Guid userId) =>
        database.FinancialSpaces.Where(space => space.Kind == SpaceKind.Family || space.PersonalOwnerId == userId);

    private IQueryable<SpaceSummary> Summaries(Guid userId, Guid? spaceId = null)
    {
        var visible = from space in VisibleSpaces(userId).AsNoTracking()
                      join membership in database.Memberships.AsNoTracking() on space.Id equals membership.SpaceId
                      where membership.UserId == userId && membership.IsActive && (spaceId == null || space.Id == spaceId)
                      select new { Space = space, membership.Role };
        if (guestScope is not null && userId != guestScope.OwnerId)
        {
            visible = visible.Where(row => row.Space.Kind == SpaceKind.Family &&
                (row.Role == SpaceRole.Editor || row.Role == SpaceRole.Reader) &&
                database.Memberships.Any(owner => owner.SpaceId == row.Space.Id && owner.IsActive &&
                    owner.Role == SpaceRole.Owner && owner.UserId == guestScope.OwnerId));
        }
        return visible.OrderBy(row => row.Space.Name).ThenBy(row => row.Space.Id)
            .Select(row => new SpaceSummary(row.Space.Id, row.Space.Name, row.Space.Kind, row.Role, row.Space.TimeZone));
    }
}
