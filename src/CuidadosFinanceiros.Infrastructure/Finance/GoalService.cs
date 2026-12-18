using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record GoalOverview(FinancialGoal Goal, decimal Saved)
{
    public decimal Ratio => Saved / Goal.Target;
    public decimal? MonthlyRequired(DateOnly today) => GoalMath.MonthlyRequired(Goal.Target, Saved, Goal.Deadline, today);
}
public sealed record GoalAllocation(Guid AccountId, string Account, decimal Amount);
public sealed record GoalHistoryRow(ReserveMovement Movement, string Account);
public sealed record GoalDetails(GoalOverview Overview, IReadOnlyList<GoalAllocation> Allocations, IReadOnlyList<GoalHistoryRow> History,
    DateOnly Today, int Page, int HistoryCount);

public sealed class GoalService(ApplicationDbContext database, PlanningWrites writes)
{
    public const int PageSize = 20;

    public Task<CatalogResult> SaveAsync(Guid actor, Guid space, Guid? id, Guid key, int version, GoalProfile profile,
        CancellationToken token)
    {
        profile = profile.Normalize();
        return writes.RunAsync(actor, space, key, new
        {
            Action = "goal-save", id, version, profile.Name, profile.Description, Target = PlanningWrites.Money(profile.Target),
            profile.Deadline, profile.Priority
        }, async (_, now) =>
        {
            var goal = id is { } existing ? await FindAsync(space, existing, token) : new FinancialGoal(space, now, profile);
            if (goal is null) return new(CatalogOutcome.Missing);
            if (goal.ArchivedAt is not null) return CatalogResult.Invalid("A meta está arquivada.");
            if (id is null) database.FinancialGoals.Add(goal);
            else
            {
                if (goal.Version != version) return PlanningWrites.Conflict("A meta mudou. Reabra o formulário.");
                goal.Edit(profile);
            }
            Audit(space, actor, now, id is null ? "meta_criada" : "meta_editada", goal.Id);
            return CatalogResult.Done(goal.Id);
        }, token);
    }

    public Task<CatalogResult> ChangeReserveAsync(Guid actor, Guid space, Guid goalId, Guid accountId, Guid key,
        ReservationKind kind, decimal amount, CancellationToken token) =>
        writes.RunAsync(actor, space, key, new { Action = "goal-reserve", goalId, accountId, kind, Amount = PlanningWrites.Money(amount) },
            async (financialSpace, now) =>
            {
                var goal = await FindAsync(space, goalId, token);
                if (goal is null) return new(CatalogOutcome.Missing);
                if (goal.ArchivedAt is not null) return CatalogResult.Invalid("A meta está arquivada.");
                if (kind is not (ReservationKind.Contribution or ReservationKind.Withdrawal) ||
                    !FinancialAmount.IsValid(amount) || amount <= 0)
                    return CatalogResult.Invalid("Informe um valor positivo com até duas casas decimais.");
                if (!await database.FinancialAccounts.AnyAsync(a => a.SpaceId == space && a.Id == accountId && a.ArchivedAt == null, token))
                    return CatalogResult.Invalid("Selecione uma conta ativa deste espaço.");

                var today = FinancialDates.LocalDate(now, financialSpace.TimeZone);
                var journal = database.ReserveMovements.Where(m => m.SpaceId == space && m.AccountId == accountId);
                if (kind == ReservationKind.Contribution)
                {
                    var balance = await database.CashMovements.Where(m => m.SpaceId == space && m.AccountId == accountId &&
                        m.EffectiveDate <= today).SumAsync(m => m.Amount, token);
                    var alreadyReserved = await journal.SumAsync(m => m.Amount, token);
                    if (amount > balance - alreadyReserved)
                        return CatalogResult.Invalid("O valor excede o saldo livre desta conta.");
                }
                else if (amount > await journal.Where(m => m.GoalId == goalId).SumAsync(m => m.Amount, token))
                    return CatalogResult.Invalid("O valor excede a reserva desta meta na conta selecionada.");

                database.ReserveMovements.Add(new ReserveMovement(space, goalId, accountId, kind,
                    kind == ReservationKind.Contribution ? amount : -amount, today, now, actor));
                Audit(space, actor, now, kind == ReservationKind.Contribution ? "meta_contribuicao" : "meta_retirada", goalId);
                return CatalogResult.Done(goalId);
            }, token);

    public Task<CatalogResult> ArchiveAsync(Guid actor, Guid space, Guid id, Guid key, CancellationToken token) =>
        writes.RunAsync(actor, space, key, new { Action = "goal-archive", id }, async (_, now) =>
        {
            var goal = await FindAsync(space, id, token);
            if (goal is null) return new(CatalogOutcome.Missing);
            if (goal.ArchivedAt is not null) return CatalogResult.Done(id);
            if (await database.ReserveMovements.Where(m => m.SpaceId == space && m.GoalId == id).SumAsync(m => m.Amount, token) != 0)
                return CatalogResult.Invalid("Retire as reservas da meta antes de arquivá-la.");
            goal.ArchivedAt = now;
            Audit(space, actor, now, "meta_arquivada", id);
            return CatalogResult.Done(id);
        }, token);

    public Task<List<GoalOverview>> ListAsync(Guid space, CancellationToken token) =>
        Summaries(space).Select(g => new GoalOverview(g, database.ReserveMovements
            .Where(m => m.SpaceId == space && m.GoalId == g.Id).Sum(m => m.Amount))).ToListAsync(token);

    internal Task<List<GoalOverview>> DashboardAsync(Guid space, CancellationToken token) =>
        Summaries(space).Where(g => g.ArchivedAt == null).Take(3)
            .Select(g => new GoalOverview(g, database.ReserveMovements.Where(m => m.SpaceId == space && m.GoalId == g.Id)
                .Sum(m => m.Amount))).ToListAsync(token);

    public async Task<GoalDetails?> DetailsAsync(Guid space, Guid goalId, DateOnly today, int page, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var goal = await Summaries(space).SingleOrDefaultAsync(g => g.Id == goalId, token);
        if (goal is null) return null;
        var ledger = database.ReserveMovements.AsNoTracking().Where(m => m.SpaceId == space && m.GoalId == goalId);
        var accounts = database.FinancialAccounts.AsNoTracking().Where(a => a.SpaceId == space);
        var allocations = await (from m in ledger
                                 join account in accounts on m.AccountId equals account.Id
                                 group m by new { account.Id, account.Name } into entry
                                 where entry.Sum(m => m.Amount) > 0
                                 orderby entry.Key.Name
                                 select new GoalAllocation(entry.Key.Id, entry.Key.Name, entry.Sum(m => m.Amount))).ToListAsync(token);
        var count = await ledger.CountAsync(token);
        var current = Math.Clamp(page, 1, Math.Max(1, (count + PageSize - 1) / PageSize));
        var history = await (from movement in ledger
                             join account in accounts on movement.AccountId equals account.Id
                             orderby movement.RecordedAt descending, movement.Id
                             select new GoalHistoryRow(movement, account.Name))
                             .Skip((current - 1) * PageSize).Take(PageSize).ToListAsync(token);
        await transaction.CommitAsync(token);
        return new(new(goal, allocations.Sum(a => a.Amount)), allocations, history, today, current, count);
    }

    public Task<FinancialGoal?> ProfileAsync(Guid space, Guid id, CancellationToken token) =>
        Summaries(space).SingleOrDefaultAsync(g => g.Id == id, token);

    private IQueryable<FinancialGoal> Summaries(Guid space) =>
        database.FinancialGoals.AsNoTracking().Where(g => g.SpaceId == space)
            .OrderBy(g => g.ArchivedAt != null).ThenByDescending(g => g.Priority).ThenBy(g => g.Deadline == null)
            .ThenBy(g => g.Deadline).ThenBy(g => g.Name).ThenBy(g => g.Id);

    private Task<FinancialGoal?> FindAsync(Guid space, Guid id, CancellationToken token) =>
        database.FinancialGoals.SingleOrDefaultAsync(g => g.SpaceId == space && g.Id == id, token);

    private void Audit(Guid space, Guid actor, DateTimeOffset now, string action, Guid goal) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, action, now, goal));
}
