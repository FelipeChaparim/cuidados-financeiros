using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class ReservationJournal(ApplicationDbContext database)
{
    internal async Task ReleaseForCashAsync(Guid space, Guid account, decimal cashAfterPosting, Guid operation,
        Guid actor, DateOnly today, DateTimeOffset now, CancellationToken token)
    {
        var allocations = await database.ReserveMovements.AsNoTracking().Where(m => m.SpaceId == space && m.AccountId == account)
            .GroupBy(m => m.GoalId).Select(group => new
            {
                Goal = group.Key, Amount = group.Sum(m => m.Amount), LastChange = group.Max(m => m.RecordedAt)
            }).Where(item => item.Amount > 0).OrderByDescending(item => item.LastChange).ThenBy(item => item.Goal).ToListAsync(token);

        var toRelease = GoalMath.ReleaseRequired(allocations.Sum(item => item.Amount), cashAfterPosting);
        foreach (var allocation in allocations)
        {
            if (toRelease == 0) break;
            var amount = Math.Min(toRelease, allocation.Amount);
            database.ReserveMovements.Add(new ReserveMovement(space, allocation.Goal, account, ReservationKind.CashRelease,
                -amount, today, now, actor, operation));
            database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, "meta_reserva_liberada_caixa", now, allocation.Goal));
            toRelease -= amount;
        }
    }
}
