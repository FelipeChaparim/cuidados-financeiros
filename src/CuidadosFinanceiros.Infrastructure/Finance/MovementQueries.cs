using System.Data;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public enum MovementOrder { Recent, Oldest, Highest, Lowest, Description }

public sealed record MovementFilter(string? Search, CashOperationKind? Kind, CashStatus? Status, Guid? AccountId,
    Guid? CategoryId, DateOnly? From, DateOnly? To, MovementOrder Order, int Page);
public sealed record MovementRow(Guid Id, CashOperationKind Kind, CashStatus Status, string Description,
    decimal Amount, decimal Fee, DateOnly DisplayDate, DateOnly Competence, string AccountName,
    string? DestinationName, string? CategoryName, string? ParentName, CashRelation? Relation, decimal CashImpact = 0);
public sealed record MovementList(IReadOnlyList<MovementRow> Rows, int Page, int Count);
public sealed record MovementAccount(Guid Id, string Name, bool Archived);
public sealed record MovementCategory(Guid Id, string Name, string? ParentName, CategoryKind Kind, bool Archived);
public sealed record MovementOptions(IReadOnlyList<MovementAccount> Accounts, IReadOnlyList<MovementCategory> Categories);
public sealed record MovementRevision(int Version, string Action, DateTimeOffset RecordedAt, CashEntry Previous, string Author);
public sealed record PayableCounts(int Pending, int Late);
public sealed record MovementDetails(CashOperation Operation, MovementRow Row, IReadOnlyList<MovementRevision> Revisions,
    IReadOnlyList<MovementRow> Related, bool Corrected, decimal Remaining, bool CanReverse, bool CanEdit, string Author);

public sealed class MovementQueries(ApplicationDbContext database, MovementEngine engine)
{
    public const int PageSize = 15;

    public async Task<MovementList> ListAsync(Guid spaceId, MovementFilter filter, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var source = database.CashOperations.AsNoTracking().Where(o => o.SpaceId == spaceId && o.Kind != CashOperationKind.Opening);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var search = filter.Search.Trim();
            search = search[..Math.Min(search.Length, 80)].Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = "%" + search + "%";
            source = source.Where(o => EF.Functions.ILike(o.Description, pattern, "\\") ||
                (o.Notes != null && EF.Functions.ILike(o.Notes, pattern, "\\")));
        }
        if (filter.Kind is { } kind) source = source.Where(o => o.Kind == kind);
        if (filter.Status is { } status) source = source.Where(o => o.Status == status);
        if (filter.AccountId is { } account) source = source.Where(o => o.AccountId == account || o.DestinationId == account);
        if (filter.CategoryId is { } category)
            source = source.Where(o => o.CategoryId == category || database.Categories.Any(c =>
                c.SpaceId == spaceId && c.Id == o.CategoryId && c.ParentId == category));
        if (filter.From is { } from) source = source.Where(o => (o.EffectiveDate ?? o.DueDate ?? o.Competence) >= from);
        if (filter.To is { } to) source = source.Where(o => (o.EffectiveDate ?? o.DueDate ?? o.Competence) <= to);

        var count = await source.CountAsync(token);
        var current = Math.Clamp(filter.Page, 1, Math.Max(1, (count + PageSize - 1) / PageSize));
        var ordered = filter.Order switch
        {
            MovementOrder.Oldest => source.OrderBy(o => o.EffectiveDate ?? o.DueDate ?? o.Competence),
            MovementOrder.Highest => source.OrderByDescending(o => o.Amount),
            MovementOrder.Lowest => source.OrderBy(o => o.Amount),
            MovementOrder.Description => source.OrderBy(o => o.Description),
            _ => source.OrderByDescending(o => o.EffectiveDate ?? o.DueDate ?? o.Competence)
        };
        var rows = await Project(ordered.ThenByDescending(o => o.RecordedAt).ThenBy(o => o.Id)
            .Skip((current - 1) * PageSize).Take(PageSize)).ToListAsync(token);
        await transaction.CommitAsync(token);
        return new(rows, current, count);
    }

    public async Task<MovementDetails?> DetailsAsync(Guid spaceId, Guid id, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var source = database.CashOperations.AsNoTracking().Where(o => o.SpaceId == spaceId);
        var selected = source.Where(o => o.Id == id && o.Kind != CashOperationKind.Opening);
        var operation = await selected.SingleOrDefaultAsync(token);
        if (operation is null) return null;
        var row = await Project(selected).SingleAsync(token);
        var revisions = await database.CashRevisions.AsNoTracking().Where(r => r.SpaceId == spaceId && r.OperationId == id)
            .OrderByDescending(r => r.Version).ToListAsync(token);
        var authors = await ParticipantIdentity.LabelsAsync(database, spaceId, revisions.Select(r => r.ActorId).Append(operation.ActorId), token);
        var related = await Project(source.Where(o => o.RelatedOperationId == id || o.Id == operation.RelatedOperationId)
            .OrderByDescending(o => o.RecordedAt).ThenBy(o => o.Id)).ToListAsync(token);
        var corrected = await engine.HasCorrectionAsync(spaceId, id, token);
        var returned = await engine.RefundedAsync(spaceId, id, token);
        var remaining = operation.RemainingRefund(returned);
        var direct = operation.Kind != CashOperationKind.Reversal;
        var canReverse = operation.Status == CashStatus.Realized && !operation.IsInvoiceSettlement() && !corrected && remaining > 0 &&
            (direct || (operation.Relation == CashRelation.Refund && !related.Any(r => r.Relation == CashRelation.UndoRefund)));
        var canEdit = direct && !operation.IsInvoiceSettlement() && !corrected && operation.Status != CashStatus.Cancelled &&
            (returned == 0 || operation.SupportsPartialRefund());
        await transaction.CommitAsync(token);

        return new(operation, row, revisions.Select(r => new MovementRevision(r.Version, r.Action, r.RecordedAt,
            JsonSerializer.Deserialize<CashEntry>(r.Snapshot)!, authors[r.ActorId])).ToArray(), related, corrected, remaining, canReverse, canEdit,
            authors[operation.ActorId]);
    }

    public async Task<MovementOptions> OptionsAsync(Guid spaceId, CancellationToken token)
    {
        var accounts = await database.FinancialAccounts.AsNoTracking().Where(a => a.SpaceId == spaceId)
            .OrderBy(a => a.Name).ThenBy(a => a.Id)
            .Select(a => new MovementAccount(a.Id, a.Name, a.ArchivedAt != null)).ToListAsync(token);
        var categories = await database.Categories.AsNoTracking().Where(c => c.SpaceId == spaceId)
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new MovementCategory(c.Id, c.Name,
                database.Categories.Where(p => p.SpaceId == spaceId && p.Id == c.ParentId).Select(p => p.Name).FirstOrDefault(), c.Kind,
                c.ArchivedAt != null)).ToListAsync(token);
        return new(accounts, categories);
    }

    internal Task<List<MovementRow>> RecentAsync(Guid spaceId, DateOnly from, DateOnly to, CancellationToken token) =>
        Project(database.CashOperations.AsNoTracking().Where(o => o.SpaceId == spaceId && o.Status == CashStatus.Realized &&
            o.Kind != CashOperationKind.Opening && o.EffectiveDate >= from && o.EffectiveDate <= to)
            .OrderByDescending(o => o.EffectiveDate).ThenByDescending(o => o.RecordedAt).ThenBy(o => o.Id).Take(7),
            includeCashImpact: true).ToListAsync(token);

    internal async Task<PayableCounts> CountPayablesAsync(Guid spaceId, DateOnly today, CancellationToken token) =>
        await database.CashOperations.Where(o => o.SpaceId == spaceId && o.Status == CashStatus.Pending &&
            (o.Kind == CashOperationKind.Expense || o.Kind == CashOperationKind.Transfer && o.Fee > 0))
            .GroupBy(_ => 1).Select(group => new PayableCounts(group.Count(), group.Count(o => o.DueDate < today)))
            .SingleOrDefaultAsync(token) ?? new(0, 0);

    private IQueryable<MovementRow> Project(IQueryable<CashOperation> query, bool includeCashImpact = false) => query.Select(o => new MovementRow(
        o.Id, o.Kind, o.Status, o.Description, o.Amount, o.Fee, o.EffectiveDate ?? o.DueDate ?? o.Competence, o.Competence,
        database.FinancialAccounts.Where(a => a.SpaceId == o.SpaceId && a.Id == o.AccountId).Select(a => a.Name).First(),
        database.FinancialAccounts.Where(a => a.SpaceId == o.SpaceId && a.Id == o.DestinationId).Select(a => a.Name).FirstOrDefault(),
        database.Categories.Where(c => c.SpaceId == o.SpaceId && c.Id == o.CategoryId).Select(c => c.Name).FirstOrDefault(),
        (from category in database.Categories
         join parent in database.Categories on new { category.SpaceId, Id = category.ParentId } equals new { parent.SpaceId, Id = (Guid?)parent.Id }
         where category.SpaceId == o.SpaceId && category.Id == o.CategoryId
         select parent.Name).FirstOrDefault(), o.Relation, includeCashImpact
            ? database.CashMovements.Where(m => m.SpaceId == o.SpaceId && m.OperationId == o.Id).Sum(m => m.Amount)
            : 0));

}
