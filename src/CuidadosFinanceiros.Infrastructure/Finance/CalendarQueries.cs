using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record CalendarEvent(ProjectedEntry Entry, bool Realized, string Account)
{
    public bool IsLate(DateOnly today) => !Realized && Entry.Date < today;
}

public sealed record FinancialCalendar(SpaceSummary Space, DateOnly Today, DateOnly Month, DateOnly SimulatedThrough,
    IReadOnlyList<CalendarEvent> Events, IReadOnlyList<CalendarEvent> Overdue, IReadOnlyList<MovementAccount> Accounts,
    IReadOnlyList<CategorySummary> Categories, bool ProcessingPending);

public sealed class CalendarQueries(ApplicationDbContext database, SpaceAccess spaces, ProjectionQueries projection,
    CardQueries cards, CategoryCatalog categories, TimeProvider clock)
{
    public static readonly DateOnly LastSupportedMonth = new(9999, 12, 1);

    public async Task<FinancialCalendar?> ReadAsync(Guid actor, Guid spaceId, DateOnly? month, Guid? accountId, Guid? categoryId,
        CancellationToken token)
    {
        var visible = await spaces.FindAsync(actor, spaceId, token);
        if (visible is null) return null;
        var today = FinancialDates.LocalDate(clock.GetUtcNow(), visible.TimeZone);
        var reference = month ?? today;
        var start = new DateOnly(reference.Year, reference.Month, 1);
        var end = new DateOnly(start.Year, start.Month, DateTime.DaysInMonth(start.Year, start.Month));
        var through = end < today ? today : end;
        var simulateThrough = today.AddMonths(12);
        var materialized = projection.MaterializedThrough(today, through);
        await projection.PrepareAsync(spaceId, materialized, token);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var space = await spaces.FindAsync(actor, spaceId, token);
        if (space is null) return null;
        var accounts = await database.FinancialAccounts.AsNoTracking().Where(a => a.SpaceId == spaceId)
            .OrderBy(a => a.Name).ThenBy(a => a.Id).Select(a => new MovementAccount(a.Id, a.Name, a.ArchivedAt != null)).ToListAsync(token);
        var choices = await categories.ListAsync(spaceId, token);
        var names = accounts.ToDictionary(a => a.Id, a => a.Name);
        if ((accountId is { } account && !names.ContainsKey(account)) ||
            (categoryId is { } category && choices.All(c => c.Id != category))) return null;

        var eligibleCategories = choices.Where(c => c.Id == categoryId || c.ParentId == categoryId).Select(c => c.Id).ToHashSet();
        bool Matches(ProjectedEntry entry) => categoryId is null ||
            entry.Cash?.CategoryId is { } id && eligibleCategories.Contains(id) ||
            entry.Statement?.CategoryIds.Any(eligibleCategories.Contains) == true;

        var position = await cards.ReadPositionAsync(spaceId, token);
        var selected = accountId is { } id ? new[] { id } : [];
        var commitments = await projection.ReadCommitmentsAsync(spaceId, today, through, selected, position,
            includeInvoiceDetails: true, token, simulateThrough);
        var late = new List<CalendarEvent>();
        var events = new List<CalendarEvent>();
        void AddPending(ProjectedEntry entry, string accountName)
        {
            if (!Matches(entry)) return;
            var item = new CalendarEvent(entry, false, accountName);
            if (entry.Date >= start && entry.Date <= end) events.Add(item);
            if (item.IsLate(today)) late.Add(item);
        }

        foreach (var entry in commitments.Entries.Where(entry => entry.Cash?.Kind != CashOperationKind.Transfer))
            AddPending(entry, Name(entry.AccountId));
        foreach (var transfer in commitments.Entries.Where(entry => entry.Cash?.Kind == CashOperationKind.Transfer)
            .GroupBy(entry => entry.OperationId))
        {
            var first = transfer.First();
            AddPending(first with { Amount = transfer.Sum(entry => entry.Amount) },
                string.Join(" → ", transfer.Select(entry => Name(entry.AccountId))));
        }

        var posted = await (from operation in database.CashOperations.AsNoTracking()
                            join occurrence in database.RecurrenceOccurrences.AsNoTracking()
                                on new { operation.SpaceId, Id = (Guid?)operation.Id } equals new { occurrence.SpaceId, Id = occurrence.CashId }
                                into linked
                            from occurrence in linked.DefaultIfEmpty()
                            where operation.SpaceId == spaceId && operation.Status == CashStatus.Realized &&
                                operation.Kind != CashOperationKind.Opening && operation.EffectiveDate >= start &&
                                operation.EffectiveDate <= end &&
                                (accountId == null || operation.AccountId == accountId || operation.DestinationId == accountId)
                            select new
                            {
                                operation.Id, operation.Description, operation.AccountId, operation.DestinationId, operation.CategoryId,
                                operation.Kind, Date = operation.EffectiveDate!.Value,
                                Amount = database.CashMovements.Where(m => m.SpaceId == spaceId && m.OperationId == operation.Id &&
                                    (accountId == null || m.AccountId == accountId)).Sum(m => m.Amount),
                                Series = occurrence == null ? (Guid?)null : occurrence.SeriesId,
                                Ordinal = occurrence == null ? (int?)null : occurrence.Ordinal
                            }).ToListAsync(token);
        foreach (var operation in posted)
        {
            var entry = new ProjectedEntry(operation.Date, operation.Amount, operation.Description, operation.AccountId, false,
                OperationId: operation.Id, Cash: new(operation.Kind, operation.CategoryId, operation.Series, operation.Ordinal));
            if (Matches(entry))
                events.Add(new(entry, true, operation.DestinationId is { } to
                    ? $"{Name(operation.AccountId)} → {Name(to)}" : Name(operation.AccountId)));
        }

        var processing = await projection.IsProcessingAsync(spaceId, materialized, token);
        await transaction.CommitAsync(token);
        return new(space, today, start, simulateThrough, Ordered(events), Ordered(late), accounts, choices, processing);

        string Name(Guid? account) => account is { } applied ? names[applied] : "Sem conta sugerida";
    }

    private static CalendarEvent[] Ordered(IEnumerable<CalendarEvent> items) =>
        items.OrderBy(item => item.Entry.Date).ThenBy(item => item.Realized).ThenBy(item => item.Entry.Label).ToArray();
}
