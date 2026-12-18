using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record BudgetItem(Guid? CategoryId, string Name, int Version, BudgetUsage Usage)
{
    public bool General => CategoryId is null;
}
public sealed record BudgetMonth(DateOnly Month, DateOnly Through, bool ProcessingPending, IReadOnlyList<BudgetItem> Items,
    IReadOnlyList<DateOnly> History, IReadOnlyList<BudgetLimit> Revisions, IReadOnlyList<CategorySummary> Categories);

public sealed class BudgetService(ApplicationDbContext database, PlanningWrites writes, SpaceAccess access, TimeProvider clock,
    CompetenceQueries competence, RecurringQueries recurring, RecurringEngine schedule, ProjectionQueries projection, CategoryCatalog categories)
{
    public static bool ValidMonth(DateOnly month) => month.Day == 1 && month < new DateOnly(9999, 12, 1);

    public Task<CatalogResult> SetLimitAsync(Guid actor, Guid space, DateOnly month, Guid? category, Guid key, int version,
        decimal amount, CancellationToken token) =>
        writes.RunAsync(actor, space, key, new { Action = "budget-limit", month, category, version, Amount = PlanningWrites.Money(amount) },
            async (_, now) =>
            {
                if (!ValidMonth(month) || !FinancialAmount.IsValid(amount) || amount <= 0)
                    return CatalogResult.Invalid("Informe um mês e um limite positivo com até duas casas decimais.");
                if (category is { } id && !await database.Categories.AnyAsync(c => c.SpaceId == space && c.Id == id &&
                    c.Kind == CategoryKind.Expense && c.ArchivedAt == null, token))
                    return CatalogResult.Invalid("Selecione uma categoria de despesa ativa deste espaço.");

                var current = await database.BudgetLimits.Where(b => b.SpaceId == space && b.Month == month && b.CategoryId == category)
                    .OrderByDescending(b => b.Version).FirstOrDefaultAsync(token);
                if (current is not null && current.Amount == amount) return CatalogResult.Done(current.Id);
                if ((current?.Version ?? 0) != version) return PlanningWrites.Conflict("O limite mudou. Reabra o formulário.");
                var limit = new BudgetLimit(space, month, category, version + 1, amount, actor, now);
                database.BudgetLimits.Add(limit);
                database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, "orcamento_limite_registrado", now, limit.Id));
                return CatalogResult.Done(limit.Id);
            }, token);

    public Task<CatalogResult> ReplicateAsync(Guid actor, Guid space, DateOnly month, Guid key, CancellationToken token) =>
        writes.RunAsync(actor, space, key, new { Action = "budget-copy", month }, async (_, now) =>
        {
            if (!ValidMonth(month) || month == DateOnly.MinValue) return CatalogResult.Invalid("Informe um mês com período anterior.");
            var current = (await Current(space, month).Select(b => b.CategoryId).ToListAsync(token)).ToHashSet();
            var previous = await Current(space, month.AddMonths(-1)).Where(b => b.CategoryId == null ||
                database.Categories.Any(c => c.SpaceId == space && c.Id == b.CategoryId && c.Kind == CategoryKind.Expense &&
                    c.ArchivedAt == null)).ToListAsync(token);
            if (previous.Count == 0) return CatalogResult.Invalid("O mês anterior não tem limites aplicáveis para replicar.");
            foreach (var item in previous.Where(item => !current.Contains(item.CategoryId)))
            {
                var limit = new BudgetLimit(space, month, item.CategoryId, 1, item.Amount, actor, now);
                database.BudgetLimits.Add(limit);
                database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, "orcamento_limite_replicado", now, limit.Id));
            }
            return CatalogResult.Done(space);
        }, token);

    public async Task<BudgetMonth?> ReadAsync(Guid actor, Guid space, DateOnly month, CancellationToken token)
    {
        var visible = await access.FindAsync(actor, space, token);
        if (visible is null || !ValidMonth(month)) return null;
        var today = FinancialDates.LocalDate(clock.GetUtcNow(), visible.TimeZone);
        var through = schedule.Horizon(today);
        if (month.AddMonths(1) > today) await projection.PrepareAsync(space, through, token);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        if (await access.FindAsync(actor, space, token) is null) return null;
        var choices = (await categories.ListAsync(space, token)).Where(c => c.Kind == CategoryKind.Expense).ToArray();
        var limits = await Current(space, month).ToListAsync(token);
        var history = await database.BudgetLimits.Where(b => b.SpaceId == space).Select(b => b.Month)
            .Distinct().OrderByDescending(m => m).Take(24).ToListAsync(token);
        var revisions = await database.BudgetLimits.AsNoTracking().Where(b => b.SpaceId == space && b.Month == month)
            .OrderByDescending(b => b.RecordedAt).ThenByDescending(b => b.Version).ThenBy(b => b.Id).Take(50).ToListAsync(token);
        var booked = limits.Count == 0 ? [] : await competence.ReadClassifiedAsync(space, month, month.AddMonths(1), today, token);
        var items = await UsageAsync(space, month, today, through, limits, choices, booked, token);
        var pending = month.AddMonths(1) > today && await schedule.Pending(space, through).AnyAsync(token);
        await transaction.CommitAsync(token);
        return new(month, through, pending, items, history, revisions, choices);
    }

    internal async Task<IReadOnlyList<BudgetItem>> DashboardAsync(Guid space, DateOnly month, DateOnly today, DateOnly through,
        IReadOnlyList<ClassifiedAmount> booked, CancellationToken token)
    {
        var limits = await Current(space, month).ToListAsync(token);
        if (limits.Count == 0) return [];
        var choices = (await categories.ListAsync(space, token)).Where(c => c.Kind == CategoryKind.Expense).ToArray();
        var items = await UsageAsync(space, month, today, through, limits, choices, booked, token);
        return items.OrderByDescending(item => item.General).ThenByDescending(item => item.Usage.ProjectedRatio).Take(4).ToArray();
    }

    private async Task<BudgetItem[]> UsageAsync(Guid space, DateOnly month, DateOnly today, DateOnly through,
        IReadOnlyList<BudgetLimit> limits, IReadOnlyList<CategorySummary> categories, IEnumerable<ClassifiedAmount> booked,
        CancellationToken token)
    {
        if (limits.Count == 0) return [];
        var end = month.AddMonths(1);
        var direct = await database.CashOperations.Where(o => o.SpaceId == space && o.Status == CashStatus.Pending &&
            o.Competence >= month && o.Competence < end && o.CategoryId != null &&
            (o.Kind == CashOperationKind.Expense || o.Kind == CashOperationKind.Transfer && o.Fee > 0))
            .GroupBy(o => o.CategoryId!.Value).Select(group => new
            {
                Category = group.Key, Amount = group.Sum(o => o.Kind == CashOperationKind.Expense ? o.Amount : o.Fee)
            }).ToListAsync(token);
        var cardForecasts = end > today
            ? await recurring.CardForecastsAsync(space, null, today, through < end ? through : end.AddDays(-1), token) : [];
        var pending = direct.Select(o => (o.Category, o.Amount)).Concat(cardForecasts
            .Where(f => f.Cycle.Due >= month && f.Cycle.Due < end).Select(f => (Category: f.CategoryId, f.Amount))).ToArray();
        var realized = booked.Where(row => row.Kind == CategoryKind.Expense).ToArray();
        var categoryMap = categories.ToDictionary(c => c.Id);
        return limits.Select(limit =>
        {
            var category = limit.CategoryId is { } id ? categoryMap[id] : null;
            var actual = realized.Where(row => category is null ||
                (category.ParentId is null ? row.RootId == category.Id : row.CategoryId == category.Id)).Sum(row => row.Amount);
            var committed = pending.Where(row => category is null || row.Category == category.Id ||
                categoryMap.TryGetValue(row.Category, out var source) && source.ParentId == category.Id).Sum(row => row.Amount);
            var name = category is null ? "Orçamento geral" : category.ParentId is { } parent
                ? $"{categoryMap[parent].Name} / {category.Name}" : category.Name;
            return new BudgetItem(limit.CategoryId, name, limit.Version, new BudgetUsage(limit.Amount, actual, committed));
        }).OrderByDescending(item => item.General).ThenBy(item => item.Name).ToArray();
    }

    private IQueryable<BudgetLimit> Current(Guid space, DateOnly month) =>
        database.BudgetLimits.AsNoTracking().Where(b => b.SpaceId == space && b.Month == month &&
            !database.BudgetLimits.Any(next => next.SpaceId == space && next.Month == month &&
                next.CategoryId == b.CategoryId && next.Version > b.Version));

    internal Task<List<BudgetLimit>> ReportLimitsAsync(Guid space, Guid? category, DateOnly from, DateOnly through,
        CancellationToken token) =>
        database.BudgetLimits.AsNoTracking().Where(b => b.SpaceId == space && b.CategoryId == category &&
            b.Month >= from && b.Month <= through && !database.BudgetLimits.Any(next => next.SpaceId == b.SpaceId &&
            next.Month == b.Month && next.CategoryId == b.CategoryId && next.Version > b.Version)).ToListAsync(token);
}
