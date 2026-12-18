using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record CategoryProfile(string Name, CategoryKind Kind, Guid? ParentId, FinanceColor Color,
    FinanceIcon Icon, bool? IsEssential);
public sealed record CategorySummary(Guid Id, string Name, CategoryKind Kind, Guid? ParentId, FinanceColor Color,
    FinanceIcon Icon, bool? IsEssential, bool IsPreset, bool Archived);

public sealed class CategoryCatalog(ApplicationDbContext database, CatalogWrites writes)
{
    public Task<List<CategorySummary>> ListAsync(Guid spaceId, CancellationToken cancellationToken) =>
        database.Categories.AsNoTracking().Where(c => c.SpaceId == spaceId).OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new CategorySummary(c.Id, c.Name, c.Kind, c.ParentId, c.Color, c.Icon, c.IsEssential,
                c.IsPreset, c.ArchivedAt != null)).ToListAsync(cancellationToken);

    public Task<CatalogResult> SaveAsync(Guid userId, Guid spaceId, Guid? categoryId, CategoryProfile profile,
        CancellationToken cancellationToken) =>
        writes.RunAsync(userId, spaceId, async (_, now) =>
        {
            FinancialCategory? category = null;
            if (categoryId is { } id)
            {
                category = await FindAsync(spaceId, id, cancellationToken);
                if (category is null)
                    return new(CatalogOutcome.Missing);
            }

            FinancialCategory? parent = null;
            if (profile.ParentId is { } parentId)
            {
                parent = await FindAsync(spaceId, parentId, cancellationToken);
                if (parent is null)
                    return CatalogResult.Invalid("Escolha uma categoria principal válida deste espaço.");
            }

            var nameKey = CatalogName.Key(profile.Name);
            if (await database.Categories.AnyAsync(c => c.SpaceId == spaceId && c.Kind == profile.Kind &&
                c.ParentId == profile.ParentId && c.NameKey == nameKey && (categoryId == null || c.Id != categoryId), cancellationToken))
                return CatalogResult.Invalid("Já existe uma categoria com esse nome nessa classificação e nível.");

            if (category is null)
            {
                category = FinancialCategory.Create(spaceId, profile.Name, profile.Kind, parent,
                    profile.Color, profile.Icon, profile.IsEssential, now);
                database.Categories.Add(category);
            }
            else
            {
                if ((category.Kind != profile.Kind || category.ParentId != profile.ParentId) &&
                    (await database.CashOperations.AnyAsync(o => o.SpaceId == spaceId && o.CategoryId == category.Id, cancellationToken) ||
                     await database.CardPurchases.AnyAsync(p => p.SpaceId == spaceId && p.CategoryId == category.Id, cancellationToken) ||
                     await database.BudgetLimits.AnyAsync(b => b.SpaceId == spaceId && b.CategoryId == category.Id, cancellationToken) ||
                     await database.RecurrenceRevisions.AnyAsync(r => r.SpaceId == spaceId && r.CategoryId == category.Id, cancellationToken)))
                    return CatalogResult.Invalid("Uma categoria já utilizada deve manter a classificação e a categoria principal.");

                var hasChildren = await database.Categories.AnyAsync(c => c.SpaceId == spaceId &&
                    c.ParentId == category.Id, cancellationToken);
                category.Edit(profile.Name, profile.Kind, parent, profile.Color, profile.Icon, profile.IsEssential, hasChildren);
            }

            Audit(spaceId, userId, categoryId is null ? "categoria_criada" : "categoria_editada", category.Id, now);
            return CatalogResult.Done(category.Id);
        }, cancellationToken);

    public Task<CatalogResult> ArchiveAsync(Guid userId, Guid spaceId, Guid categoryId, CancellationToken cancellationToken) =>
        writes.RunAsync(userId, spaceId, async (_, now) =>
        {
            var category = await FindAsync(spaceId, categoryId, cancellationToken);
            if (category is null)
                return new(CatalogOutcome.Missing);
            if (category.ArchivedAt is not null)
                return CatalogResult.Done(category.Id);

            if (await RecurringReferences.PlannedTemplates(database, spaceId).AnyAsync(r => r.CategoryId == categoryId, cancellationToken) ||
                await (from occurrence in database.RecurrenceOccurrences
                       join revision in database.RecurrenceRevisions
                           on new { occurrence.SpaceId, occurrence.SeriesId, Id = occurrence.RevisionId }
                           equals new { revision.SpaceId, revision.SeriesId, revision.Id }
                       where occurrence.SpaceId == spaceId && revision.CardId != null && revision.CategoryId == categoryId &&
                           occurrence.PurchaseId == null && !occurrence.Skipped && !occurrence.Suppressed
                       select occurrence).AnyAsync(cancellationToken))
                return CatalogResult.Invalid("Troque a categoria nas previsões recorrentes ou encerre as séries antes de arquivá-la.");
            var hasActiveChildren = await database.Categories.AnyAsync(c => c.SpaceId == spaceId &&
                c.ParentId == category.Id && c.ArchivedAt == null, cancellationToken);
            category.Archive(hasActiveChildren, now);
            Audit(spaceId, userId, "categoria_arquivada", category.Id, now);
            return CatalogResult.Done(category.Id);
        }, cancellationToken);

    private Task<FinancialCategory?> FindAsync(Guid spaceId, Guid id, CancellationToken cancellationToken) =>
        database.Categories.SingleOrDefaultAsync(c => c.SpaceId == spaceId && c.Id == id, cancellationToken);

    private void Audit(Guid spaceId, Guid userId, string action, Guid resourceId, DateTimeOffset now) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(spaceId, userId, action, now, resourceId));
}
