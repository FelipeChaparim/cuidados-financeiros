using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record RecurrenceSummary(RecurringSeries Series, RecurrenceRevision Rule);
public sealed record RecurrenceEditPoint(int Ordinal, DateOnly? Date, RecurrenceRevision Rule);
public sealed class RecurringOccurrenceView
{
    public required RecurrenceOccurrence Occurrence { get; init; }
    public CashOperation? Cash { get; init; }
    public CardPurchase? Purchase { get; init; }
    public required RecurrenceRevision Rule { get; init; }
    public bool Editable => !Occurrence.Suppressed && !Occurrence.Skipped && Occurrence.PurchaseId is null &&
        (Cash is null || Cash.Status == CashStatus.Pending && Cash.Version == Occurrence.CashVersion);
    public string Status => Cash?.Status == CashStatus.Realized || Occurrence.PurchaseId is not null ? "Confirmada"
        : Occurrence.Skipped ? "Pulada" : Occurrence.Suppressed ? "Suspensa"
        : Cash?.Status == CashStatus.Cancelled ? "Cancelada" : "Pendente";
}
public sealed record CardForecast(Guid CardId, Guid SeriesId, int Ordinal, DateOnly ExpectedDate,
    string Description, decimal Amount, CardCycle Cycle, Guid CategoryId, bool Simulated = false);

public sealed class RecurringQueries(ApplicationDbContext database)
{
    public Task<List<RecurrenceSummary>> ListAsync(Guid spaceId, CancellationToken token) =>
        (from series in database.RecurringSeries.AsNoTracking()
         where series.SpaceId == spaceId
         from rule in database.RecurrenceRevisions.AsNoTracking().Where(r => r.SpaceId == spaceId &&
             r.SeriesId == series.Id && r.RestatedAtVersion == null).OrderByDescending(r => r.FromOrdinal).Take(1)
         orderby series.State, rule.Description, series.Id
         select new RecurrenceSummary(series, rule)).ToListAsync(token);

    public Task<RecurringSeries?> SeriesAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.RecurringSeries.AsNoTracking().SingleOrDefaultAsync(s => s.SpaceId == spaceId && s.Id == id, token);

    public Task<List<RecurrenceRevision>> PlanAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.RecurrenceRevisions.AsNoTracking().Where(r => r.SpaceId == spaceId && r.SeriesId == id &&
            r.RestatedAtVersion == null).OrderBy(r => r.FromOrdinal).ToListAsync(token);

    public async Task<RecurrenceEditPoint?> EditPointAsync(RecurringSeries series, int? requested,
        DateOnly today, CancellationToken token)
    {
        var revisions = await PlanAsync(series.SpaceId, series.Id, token);
        if (requested is { } ordinal)
        {
            if (ordinal < 0) return null;
            var scheduled = RecurringEngine.DateAt(revisions, ordinal);
            if (scheduled < today || (ordinal > series.NextOrdinal && (scheduled is null ||
                !await database.RecurrenceOccurrences.AnyAsync(o => o.SpaceId == series.SpaceId && o.SeriesId == series.Id &&
                    o.Ordinal == ordinal, token))))
                return null;
            return new(ordinal, scheduled, RecurringEngine.RevisionAt(revisions, ordinal));
        }

        var low = 0;
        var high = series.NextOrdinal;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (RecurringEngine.DateAt(revisions, middle) < today) low = middle + 1;
            else high = middle;
        }
        var date = RecurringEngine.DateAt(revisions, low);
        return date < today ? null : new(low, date, RecurringEngine.RevisionAt(revisions, low));
    }

    public Task<int> OccurrenceCountAsync(Guid spaceId, Guid id, CancellationToken token) => Occurrences(spaceId, id).CountAsync(token);

    public Task<List<RecurringOccurrenceView>> OccurrencesAsync(Guid spaceId, Guid id, int offset, int size, CancellationToken token) =>
        Occurrences(spaceId, id).OrderByDescending(o => o.Occurrence.Ordinal).Skip(offset).Take(size).ToListAsync(token);

    public Task<RecurringOccurrenceView?> OccurrenceAsync(Guid spaceId, Guid id, int ordinal, CancellationToken token) =>
        Occurrences(spaceId, id).SingleOrDefaultAsync(o => o.Occurrence.Ordinal == ordinal, token);

    public async Task<IReadOnlyList<CardForecast>> CardForecastsAsync(Guid spaceId, Guid? cardId, DateOnly today,
        DateOnly through, CancellationToken token)
    {
        var rows = await (from occurrence in database.RecurrenceOccurrences.AsNoTracking()
                          join revision in database.RecurrenceRevisions.AsNoTracking()
                              on new { occurrence.SpaceId, occurrence.SeriesId, Id = occurrence.RevisionId }
                              equals new { revision.SpaceId, revision.SeriesId, revision.Id }
                          join card in database.CreditCards.AsNoTracking() on new { revision.SpaceId, Id = revision.CardId }
                              equals new { card.SpaceId, Id = (Guid?)card.Id }
                          where occurrence.SpaceId == spaceId && (cardId == null || card.Id == cardId) &&
                              occurrence.CashId == null && occurrence.PurchaseId == null && !occurrence.Skipped &&
                              !occurrence.Suppressed && occurrence.ExpectedDate <= through
                          orderby occurrence.ExpectedDate, occurrence.SeriesId, occurrence.Ordinal
                          select new { occurrence, revision.Description, revision.CategoryId, card }).ToListAsync(token);
        return rows.Select(row => new CardForecast(row.card.Id, row.occurrence.SeriesId, row.occurrence.Ordinal,
            row.occurrence.ExpectedDate, row.Description, row.occurrence.Amount,
            row.card.Cycle(row.occurrence.ExpectedDate < today ? today : row.occurrence.ExpectedDate), row.CategoryId)).ToArray();
    }

    private IQueryable<RecurringOccurrenceView> Occurrences(Guid spaceId, Guid id) =>
        from occurrence in database.RecurrenceOccurrences.AsNoTracking()
        join revision in database.RecurrenceRevisions.AsNoTracking()
            on new { occurrence.SpaceId, occurrence.SeriesId, Id = occurrence.RevisionId }
            equals new { revision.SpaceId, revision.SeriesId, revision.Id }
        join cash in database.CashOperations.AsNoTracking() on new { occurrence.SpaceId, Id = occurrence.CashId }
            equals new { cash.SpaceId, Id = (Guid?)cash.Id } into linked
        from cash in linked.DefaultIfEmpty()
        join purchase in database.CardPurchases.AsNoTracking() on new { occurrence.SpaceId, Id = occurrence.PurchaseId }
            equals new { purchase.SpaceId, Id = (Guid?)purchase.Id } into purchases
        from purchase in purchases.DefaultIfEmpty()
        where occurrence.SpaceId == spaceId && occurrence.SeriesId == id
        select new RecurringOccurrenceView { Occurrence = occurrence, Cash = cash, Purchase = purchase, Rule = revision };
}
