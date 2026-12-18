using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;

namespace CuidadosFinanceiros.Infrastructure.Finance;

internal static class RecurringReferences
{
    internal static IQueryable<RecurrenceRevision> PlannedTemplates(ApplicationDbContext database, Guid space) =>
        from revision in database.RecurrenceRevisions
        join series in database.RecurringSeries on new { revision.SpaceId, Id = revision.SeriesId }
            equals new { series.SpaceId, series.Id }
        where series.SpaceId == space && revision.RestatedAtVersion == null &&
            ((series.NextDate != null && (series.State != RecurrenceState.Cancelled || series.NextDate < series.StoppedFrom) &&
              !database.RecurrenceRevisions.Any(next => next.SpaceId == space && next.SeriesId == series.Id &&
                  next.RestatedAtVersion == null && next.FromOrdinal > revision.FromOrdinal && next.FromOrdinal <= series.NextOrdinal)) ||
             (series.State == RecurrenceState.Paused && database.RecurrenceOccurrences.Any(o => o.SpaceId == space &&
                 o.SeriesId == series.Id && o.RevisionId == revision.Id && o.Suppressed && o.ScheduledDate >= series.StoppedFrom &&
                 !database.RecurrenceRevisions.Any(next => next.SpaceId == space && next.SeriesId == series.Id &&
                     next.RestatedAtVersion == null && next.FromOrdinal > revision.FromOrdinal && next.FromOrdinal <= o.Ordinal))))
        select revision;
}
