using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record AccountProfile(string Name, AccountKind Kind, string? Institution, FinanceColor Color, FinanceIcon Icon);
public sealed record AccountSummary(Guid Id, string Name, AccountKind Kind, string? Institution, FinanceColor Color,
    FinanceIcon Icon, bool Archived, decimal Balance, decimal Reserved = 0)
{
    public decimal Available => Balance - Reserved;
}
public sealed record CashHistoryItem(CashOperationKind Kind, decimal Amount, DateOnly Date, string? Reason, Guid OperationId, string Description);
public sealed record AccountDetails(AccountSummary Account, CashHistoryItem Opening, IReadOnlyList<CashHistoryItem> History,
    int Page, int HistoryCount);

public sealed class AccountCatalog(ApplicationDbContext database, CatalogWrites writes, MovementEngine motor)
{
    public const int PageSize = 15;

    public Task<List<AccountSummary>> ListAsync(Guid spaceId, DateOnly today, CancellationToken cancellationToken) =>
        Summaries(spaceId, today).ToListAsync(cancellationToken);

    public async Task<AccountDetails?> FindAsync(Guid spaceId, Guid accountId, DateOnly today,
        int page, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var account = await Summaries(spaceId, today, accountId).SingleOrDefaultAsync(cancellationToken);
        if (account is null)
            return null;

        var openings = database.CashOperations.AsNoTracking().Where(o => o.SpaceId == spaceId &&
            o.AccountId == accountId && o.Kind == CashOperationKind.Opening && o.EffectiveDate <= today);
        var opening = await openings.Select(o => new CashHistoryItem(o.Kind, o.Amount, o.EffectiveDate!.Value,
            o.Reason, o.Id, o.Description)).SingleAsync(cancellationToken);
        var posted = from movement in database.CashMovements.AsNoTracking()
                     join operation in database.CashOperations.AsNoTracking()
                         on new { movement.SpaceId, Id = movement.OperationId } equals new { operation.SpaceId, operation.Id }
                     where movement.SpaceId == spaceId && movement.AccountId == accountId && movement.EffectiveDate <= today
                     select new { operation.Id, operation.Kind, movement.Amount, Date = movement.EffectiveDate,
                         operation.Reason, operation.Description, operation.RecordedAt, movement.Line };
        var zeroOpening = openings.Where(o => o.Amount == 0).Select(o => new
        {
            o.Id, o.Kind, o.Amount, Date = o.EffectiveDate!.Value, o.Reason, o.Description, o.RecordedAt, Line = (short)0
        });
        var historyQuery = posted.Concat(zeroOpening);
        var count = await historyQuery.CountAsync(cancellationToken);
        var currentPage = Math.Clamp(page, 1, (count - 1) / PageSize + 1);
        var history = await historyQuery.OrderByDescending(o => o.Date).ThenByDescending(o => o.RecordedAt)
            .ThenByDescending(o => o.Id).ThenBy(o => o.Line).Skip((currentPage - 1) * PageSize).Take(PageSize)
            .Select(o => new CashHistoryItem(o.Kind, o.Amount, o.Date, o.Reason, o.Id,
                o.Line == 3 ? "Tarifa de transferência" : o.Description)).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(account, opening, history, currentPage, count);
    }

    public Task<CatalogResult> CreateAsync(Guid userId, Guid spaceId, AccountProfile profile, decimal opening,
        DateOnly date, Guid key, CancellationToken cancellationToken) =>
        writes.RunAsync(userId, spaceId, async (space, now) =>
        {
            var account = FinancialAccount.Create(spaceId, profile.Name, profile.Kind, profile.Institution, profile.Color, profile.Icon, now);
            var hash = Hash(new { account.Name, account.Kind, account.Institution, account.Color, account.Icon, date,
                Amount = opening.ToString("0.00", CultureInfo.InvariantCulture) });
            var replay = await ReuseAsync(spaceId, userId, CashOperationKind.Opening, key, hash, cancellationToken);
            if (replay is not null)
                return replay;
            if (date == default || date > FinancialDates.LocalDate(now, space.TimeZone))
                return CatalogResult.Invalid("Informe uma data de abertura que já ocorreu.");
            if (!FinancialAmount.IsValid(opening))
                return CatalogResult.Invalid("Informe um saldo inicial com até duas casas decimais.");
            if (await NameExistsAsync(spaceId, account.NameKey, null, cancellationToken))
                return CatalogResult.Invalid("Já existe uma conta com esse nome neste espaço.");

            database.FinancialAccounts.Add(account);
            var operation = CashOperation.Record(account, CashOperationKind.Opening, opening, null, date, now, userId, key, hash);
            AddOperation(operation);
            Audit(spaceId, userId, "conta_criada", account.Id, now);
            return CatalogResult.Done(account.Id);
        }, cancellationToken);

    public Task<CatalogResult> EditAsync(Guid userId, Guid spaceId, Guid accountId, AccountProfile profile,
        CancellationToken cancellationToken) =>
        writes.RunAsync(userId, spaceId, async (_, now) =>
        {
            var account = await FindAccountAsync(spaceId, accountId, cancellationToken);
            if (account is null)
                return new(CatalogOutcome.Missing);
            var nameKey = CatalogName.Key(profile.Name);
            if (await NameExistsAsync(spaceId, nameKey, accountId, cancellationToken))
                return CatalogResult.Invalid("Já existe outra conta com esse nome neste espaço.");

            account.Edit(profile.Name, profile.Kind, profile.Institution, profile.Color, profile.Icon);
            Audit(spaceId, userId, "conta_editada", account.Id, now);
            return CatalogResult.Done(account.Id);
        }, cancellationToken);

    public async Task<CatalogResult> AdjustAsync(Guid userId, Guid spaceId, Guid accountId, decimal difference,
        string reason, DateOnly date, Guid key, CancellationToken cancellationToken)
    {
        var result = await motor.AdjustAccountAsync(userId, spaceId, accountId, difference, reason, date, key, cancellationToken);
        return result.Outcome == CatalogOutcome.Success ? CatalogResult.Done(accountId) : result;
    }

    public Task<CatalogResult> ArchiveAsync(Guid userId, Guid spaceId, Guid accountId, CancellationToken cancellationToken) =>
        writes.RunAsync(userId, spaceId, async (space, now) =>
        {
            var account = await FindAccountAsync(spaceId, accountId, cancellationToken);
            if (account is null)
                return new(CatalogOutcome.Missing);
            if (account.ArchivedAt is not null)
                return CatalogResult.Done(account.Id);

            if (await database.ReserveMovements.Where(m => m.SpaceId == spaceId && m.AccountId == accountId)
                .SumAsync(m => m.Amount, cancellationToken) != 0)
                return CatalogResult.Invalid("Retire as reservas das metas antes de arquivar a conta.");
            if (await RecurringReferences.PlannedTemplates(database, spaceId).AnyAsync(r => r.AccountId == accountId, cancellationToken))
                return CatalogResult.Invalid("Troque a conta nas previsões recorrentes ou encerre as séries antes de arquivá-la.");
            if (await database.CreditCards.AnyAsync(c => c.SpaceId == spaceId && c.DefaultAccountId == accountId, cancellationToken))
                return CatalogResult.Invalid("Troque ou remova a conta padrão dos cartões antes de arquivar esta conta.");
            if (await database.CardInvoices.AnyAsync(i => i.SpaceId == spaceId && i.SuggestedAccountId == accountId &&
                ((i.ClosedTotal ?? database.CardInvoiceItems.Where(line => line.SpaceId == spaceId && line.InvoiceId == i.Id &&
                    line.CancelledAt == null).Sum(line => line.Amount)) > 0) &&
                !database.CardInvoicePayments.Any(payment => payment.SpaceId == spaceId && payment.InvoiceId == i.Id && payment.ReversalOperationId == null), cancellationToken))
                return CatalogResult.Invalid("Troque ou remova a conta sugerida das faturas a pagar antes de arquivar esta conta.");

            if (await database.CashOperations.AnyAsync(o => o.SpaceId == spaceId && o.Status == CashStatus.Pending &&
                (o.AccountId == accountId || o.DestinationId == accountId), cancellationToken))
                return CatalogResult.Invalid("Cancele ou realize as movimentações pendentes antes de arquivar a conta.");

            var balance = await BalanceAsync(spaceId, accountId, FinancialDates.LocalDate(now, space.TimeZone), cancellationToken);
            account.Archive(balance, now);
            Audit(spaceId, userId, "conta_arquivada", account.Id, now);
            return CatalogResult.Done(account.Id);
        }, cancellationToken);

    private IQueryable<AccountSummary> Summaries(Guid spaceId, DateOnly today, Guid? accountId = null) =>
        from account in database.FinancialAccounts.AsNoTracking()
        where account.SpaceId == spaceId && (accountId == null || account.Id == accountId)
        orderby account.ArchivedAt != null, account.Name, account.Id
        select new AccountSummary(account.Id, account.Name, account.Kind, account.Institution, account.Color, account.Icon,
            account.ArchivedAt != null, database.CashMovements.Where(m => m.SpaceId == spaceId && m.AccountId == account.Id
                && m.EffectiveDate <= today).Sum(m => m.Amount),
            database.ReserveMovements.Where(m => m.SpaceId == spaceId && m.AccountId == account.Id && m.Date <= today).Sum(m => m.Amount));

    private Task<FinancialAccount?> FindAccountAsync(Guid spaceId, Guid accountId, CancellationToken cancellationToken) =>
        database.FinancialAccounts.SingleOrDefaultAsync(a => a.SpaceId == spaceId && a.Id == accountId, cancellationToken);

    private Task<decimal> BalanceAsync(Guid spaceId, Guid accountId, DateOnly today, CancellationToken cancellationToken) =>
        database.CashMovements.Where(m => m.SpaceId == spaceId && m.AccountId == accountId && m.EffectiveDate <= today)
            .SumAsync(m => m.Amount, cancellationToken);

    private Task<bool> NameExistsAsync(Guid spaceId, string nameKey, Guid? exceptId, CancellationToken cancellationToken) =>
        database.FinancialAccounts.AnyAsync(a => a.SpaceId == spaceId && a.NameKey == nameKey &&
            (exceptId == null || a.Id != exceptId), cancellationToken);

    private async Task<CatalogResult?> ReuseAsync(Guid spaceId, Guid userId, CashOperationKind kind, Guid key,
        string hash, CancellationToken cancellationToken)
    {
        if (key == Guid.Empty)
            return CatalogResult.Invalid("Atualize o formulário e tente novamente.");

        var operation = await database.CashOperations.AsNoTracking().SingleOrDefaultAsync(o => o.SpaceId == spaceId &&
            o.ActorId == userId && o.Kind == kind && o.RequestKey == key, cancellationToken);
        if (operation is null)
            return null;

        return operation.RequestHash == hash ? CatalogResult.Done(operation.AccountId) :
            new(CatalogOutcome.Conflict, Error: "Esta solicitação já foi usada. Abra um novo formulário para registrar outra operação.");
    }

    private void AddOperation(CashOperation operation)
    {
        database.CashOperations.Add(operation);
        if (CashMovement.FromOperation(operation) is { } movement)
            database.CashMovements.Add(movement);
    }

    private void Audit(Guid spaceId, Guid userId, string action, Guid resourceId, DateTimeOffset now) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(spaceId, userId, action, now, resourceId));

    private static string Hash<T>(T request) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
}
