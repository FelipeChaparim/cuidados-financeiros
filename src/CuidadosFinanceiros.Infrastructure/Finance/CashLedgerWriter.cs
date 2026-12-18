using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class CashLedgerWriter(ApplicationDbContext database, ReservationJournal reservations)
{
    internal async Task<FinancialAccount> RequireAccountAsync(Guid spaceId, Guid accountId, DateOnly today,
        DateOnly? effective, CancellationToken token)
    {
        var account = await database.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.SpaceId == spaceId &&
            a.Id == accountId && a.ArchivedAt == null, token);
        if (account is null)
            throw new CatalogRuleException("Selecione uma conta ativa deste espaço.");

        if (effective is { } date)
        {
            var opening = await database.CashOperations.Where(o => o.SpaceId == spaceId && o.AccountId == accountId &&
                o.Kind == CashOperationKind.Opening).Select(o => o.EffectiveDate).SingleAsync(token);
            if (date < opening || date > today)
                throw new CatalogRuleException("A data efetiva precisa estar entre a abertura da conta e hoje.");
        }
        return account;
    }

    internal async Task AppendAsync(Guid spaceId, Guid actor, DateOnly today, DateTimeOffset now,
        IReadOnlyList<CashMovement> changes, CancellationToken token)
    {
        foreach (var group in changes.GroupBy(m => m.AccountId))
        {
            await RequireAccountAsync(spaceId, group.Key, today, group.Min(m => m.EffectiveDate), token);
            var balance = await database.CashMovements.Where(m => m.SpaceId == spaceId && m.AccountId == group.Key &&
                m.EffectiveDate <= today).SumAsync(m => m.Amount, token);
            if (!CashPosting.Fits(balance, group))
                throw new CatalogRuleException("O saldo resultante ultrapassa o limite monetário.");
            var delta = group.Sum(m => m.Amount);
            if (delta < 0)
            {
                var origin = group.GroupBy(m => m.OperationId).Last(operation => operation.Sum(m => m.Amount) < 0).Key;
                await reservations.ReleaseForCashAsync(spaceId, group.Key, balance + delta, origin, actor, today, now, token);
            }
        }
        database.CashMovements.AddRange(changes);
    }
}
