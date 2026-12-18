using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record MonthlyResult(DateOnly Month, decimal Income, decimal Expense)
{
    public decimal Net => Income - Expense;
    public decimal? SavingsRate => Income > 0 ? Net / Income : null;
}
public sealed record CategoryExpense(string Name, decimal Amount);
internal sealed record ClassifiedAmount(int Year, int Month, Guid CategoryId, Guid RootId, CategoryKind Kind, decimal Amount)
{
    internal DateOnly Period => new(Year, Month, 1);
}
internal sealed class PostedCash
{
    public CashOperation Operation { get; init; } = null!;
    public CashMovement Movement { get; init; } = null!;
    public bool Economic { get; init; }
}

public sealed class CompetenceQueries(ApplicationDbContext database, CardQueries cards)
{
    internal async Task<(MonthlyResult[] Months, CategoryExpense[] Categories, ClassifiedAmount[] SelectedExpenses)> ReadAsync(Guid spaceId,
        DateOnly firstMonth, DateOnly selectedMonth, DateOnly today, CancellationToken token)
    {
        var amounts = await ReadClassifiedAsync(spaceId, firstMonth, selectedMonth.AddMonths(1), today, token);
        var income = amounts.Where(row => row.Kind == CategoryKind.Income).ToLookup(row => row.Period, row => row.Amount);
        var expenses = amounts.Where(row => row.Kind == CategoryKind.Expense).ToLookup(row => row.Period);
        var count = (selectedMonth.Year - firstMonth.Year) * 12 + selectedMonth.Month - firstMonth.Month + 1;
        var months = Enumerable.Range(0, count).Select(offset =>
        {
            var month = firstMonth.AddMonths(offset);
            return new MonthlyResult(month, income[month].Sum(), expenses[month].Sum(row => row.Amount));
        }).ToArray();
        var selected = expenses[selectedMonth].ToArray();
        var byCategory = selected.GroupBy(row => row.RootId)
            .Select(bucket => new { Id = bucket.Key, Amount = bucket.Sum(row => row.Amount) })
            .Where(row => row.Amount != 0).ToArray();
        if (byCategory.Length == 0) return (months, [], selected);

        var ids = byCategory.Select(row => row.Id).ToArray();
        var names = await database.Categories.AsNoTracking().Where(category => category.SpaceId == spaceId && ids.Contains(category.Id))
            .ToDictionaryAsync(category => category.Id, category => category.Name, token);
        return (months, byCategory.Select(row => new CategoryExpense(names[row.Id], row.Amount))
            .OrderByDescending(category => Math.Abs(category.Amount)).ThenBy(category => category.Name).ToArray(), selected);
    }

    internal async Task<ClassifiedAmount[]> ReadClassifiedAsync(Guid spaceId, DateOnly start, DateOnly end, DateOnly today,
        CancellationToken token)
    {
        // The signed ledger already accounts for all corrections, refunds and refund reversals.
        var direct = await (from posting in CashPostings(spaceId, today)
                            join category in database.Categories on new { posting.Operation.SpaceId, Id = posting.Operation.CategoryId }
                                equals new { category.SpaceId, Id = (Guid?)category.Id }
                            where posting.Economic && posting.Operation.Competence >= start && posting.Operation.Competence < end
                            group posting.Movement by new { posting.Operation.Competence.Year, posting.Operation.Competence.Month,
                                CategoryId = category.Id, RootId = category.ParentId ?? category.Id, category.Kind } into bucket
                            select new
                            {
                                bucket.Key.Year, bucket.Key.Month, bucket.Key.CategoryId, bucket.Key.RootId, bucket.Key.Kind,
                                Amount = bucket.Sum(m => m.Amount)
                            }).ToListAsync(token);
        var credit = await cards.CompetenceItems(spaceId).Where(item => item.Due >= start && item.Due < end)
            .GroupBy(item => new { item.Due.Year, item.Due.Month, item.CategoryId, RootId = item.ParentId ?? item.CategoryId })
            .Select(bucket => new ClassifiedAmount(bucket.Key.Year, bucket.Key.Month, bucket.Key.CategoryId, bucket.Key.RootId,
                CategoryKind.Expense, bucket.Sum(i => i.Amount)))
            .ToListAsync(token);

        return direct.Select(row => new ClassifiedAmount(row.Year, row.Month, row.CategoryId, row.RootId, row.Kind,
            row.Kind == CategoryKind.Expense ? -row.Amount : row.Amount)).Concat(credit).ToArray();
    }

    internal IQueryable<PostedCash> CashPostings(Guid space, DateOnly today) =>
        from movement in database.CashMovements.AsNoTracking()
        join operation in database.CashOperations.AsNoTracking() on new { movement.SpaceId, Id = movement.OperationId }
            equals new { operation.SpaceId, operation.Id }
        where movement.SpaceId == space && operation.Status == CashStatus.Realized && movement.EffectiveDate <= today
        select new PostedCash
        {
            Operation = operation, Movement = movement,
            Economic = operation.CategoryId != null &&
                (operation.Kind == CashOperationKind.Income || operation.Kind == CashOperationKind.Expense ||
                 operation.Kind == CashOperationKind.Transfer || operation.Kind == CashOperationKind.Reversal) &&
                (operation.DestinationId == null ? movement.Line == 1 : movement.Line == 3)
        };
}
