using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public enum CatalogOutcome { Success, Missing, Forbidden, Invalid, Conflict }

public sealed record CatalogResult(CatalogOutcome Outcome, Guid? ResourceId = null, string? Error = null)
{
    internal static CatalogResult Done(Guid resourceId) => new(CatalogOutcome.Success, resourceId);
    internal static CatalogResult Invalid(string error) => new(CatalogOutcome.Invalid, Error: error);
}

public sealed class CatalogWrites(ApplicationDbContext database, SpaceAccess access, TimeProvider clock)
{
    internal async Task<CatalogResult> RunAsync(Guid userId, Guid spaceId,
        Func<FinancialSpace, DateTimeOffset, Task<CatalogResult>> change, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var (space, canWrite) = await access.LockForWriteAsync(userId, spaceId, cancellationToken);
        if (space is null)
            return new(CatalogOutcome.Missing);
        if (!canWrite)
            return new(CatalogOutcome.Forbidden);

        CatalogResult result;
        try
        {
            result = await change(space, clock.GetUtcNow());
        }
        catch (CatalogRuleException exception)
        {
            database.ChangeTracker.Clear();
            return CatalogResult.Invalid(exception.Message);
        }

        if (result.Outcome == CatalogOutcome.Success)
        {
            try
            {
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                database.ChangeTracker.Clear();
                throw;
            }
        }
        else
            database.ChangeTracker.Clear();

        return result;
    }
}

public static class FinancialDates
{
    public static DateOnly LocalDate(DateTimeOffset now, string timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, timeZone).DateTime);
}
