using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

internal sealed record SimulatedOccurrence(Guid SeriesId, int Ordinal, RecurrenceKind Kind, DateOnly Date, RecurrenceRevision Rule);

public sealed class RecurrenceForecastQueries(ApplicationDbContext database, RecurringEngine recurring)
{
    internal async Task<IReadOnlyList<SimulatedOccurrence>> ReadAsync(Guid space, DateOnly today, DateOnly through,
        CancellationToken token)
    {
        var materializedThrough = recurring.Horizon(today);
        if (through <= materializedThrough) return [];
        var start = materializedThrough.AddDays(1);
        var candidates = recurring.Pending(space, through).AsNoTracking();
        var series = await candidates.ToListAsync(token);
        if (series.Count == 0) return [];

        var plans = (await (from rule in database.RecurrenceRevisions.AsNoTracking()
                            join active in candidates on new { rule.SpaceId, Id = rule.SeriesId } equals new { active.SpaceId, active.Id }
                            where rule.RestatedAtVersion == null
                            orderby rule.FromOrdinal
                            select rule).ToListAsync(token)).ToLookup(rule => rule.SeriesId);

        // A rebuilt plan can rewind its cursor over manually edited or already materialized slots.
        var protectedSlots = (await (from occurrence in database.RecurrenceOccurrences.AsNoTracking()
                                     join active in candidates on new { occurrence.SpaceId, Id = occurrence.SeriesId }
                                         equals new { active.SpaceId, active.Id }
                                     where occurrence.Ordinal >= active.NextOrdinal &&
                                         (!occurrence.Suppressed || occurrence.Manual || occurrence.PurchaseId != null)
                                     select new { occurrence.SeriesId, occurrence.Ordinal }).ToListAsync(token))
            .Select(slot => (slot.SeriesId, slot.Ordinal)).ToHashSet();

        var projected = new List<SimulatedOccurrence>();
        foreach (var item in series)
        {
            var revisions = plans[item.Id].ToArray();
            for (var index = 0; index < revisions.Length; index++)
            {
                var revision = revisions[index];
                var schedule = revision.Schedule();
                var nextRevision = index + 1 < revisions.Length ? revisions[index + 1].FromOrdinal : int.MaxValue;
                var first = Math.Max(item.NextOrdinal, revision.FromOrdinal + schedule.FirstOffsetOnOrAfter(start));
                for (var ordinal = first; ordinal < nextRevision; ordinal++)
                {
                    if (schedule.DateAt(ordinal - revision.FromOrdinal) is not { } date || date > through || date >= item.StoppedFrom)
                        break;
                    if (!protectedSlots.Contains((item.Id, ordinal)))
                        projected.Add(new(item.Id, ordinal, item.Kind, date, revision));
                }
            }
        }
        return projected;
    }
}
