using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class MovementEngine(ApplicationDbContext database, CatalogWrites writes, CashLedgerWriter ledger)
{
    public Task<CatalogResult> CreateAsync(Guid actor, Guid spaceId, Guid key, CashEntry entry, CashStatus status,
        DateOnly? effective, bool allowSimilar, CancellationToken cancellationToken)
    {
        entry = entry.Normalize();
        return ExecuteAsync(actor, spaceId, key, new { Action = "create", Entry = EntryKey(entry), status, effective }, async context =>
        {
            var operation = CashOperation.Create(spaceId, entry, status, effective, context.Now, actor, key, context.Hash);
            await ValidateReferencesAsync(context, entry, effective, allowArchivedCategory: false);
            if (!allowSimilar && await SimilarExistsAsync(spaceId, operation, context.Token))
                return CatalogResult.Invalid("Já existe uma movimentação semelhante. Confira os dados e confirme a inclusão se for outro lançamento.");

            await AddPostingAsync(context, CashPosting.Calculate(operation));
            database.CashOperations.Add(operation);
            Audit(context, entry.Kind == CashOperationKind.Adjustment ? "saldo_ajustado" : "movimentacao_criada", operation.Id);
            return CatalogResult.Done(operation.Id);
        }, cancellationToken);
    }

    public Task<CatalogResult> AdjustAccountAsync(Guid actor, Guid spaceId, Guid accountId, decimal difference,
        string reason, DateOnly date, Guid key, CancellationToken cancellationToken)
    {
        reason = reason.Trim();
        var legacyHash = Hash(new { accountId, date, Reason = reason, Amount = difference.ToString("0.00", CultureInfo.InvariantCulture) });
        return ExecuteAsync(actor, spaceId, key, new { Action = "account-adjust", accountId, date, reason, Amount = MoneyKey(difference) }, async context =>
        {
            var legacy = await database.CashOperations.AsNoTracking().SingleOrDefaultAsync(o => o.SpaceId == spaceId &&
                o.ActorId == actor && o.Kind == CashOperationKind.Adjustment && o.RequestKey == key, context.Token);
            if (legacy is not null)
                return legacy.RequestHash == legacyHash ? CatalogResult.Done(legacy.Id) : UsedKey();

            if (!await database.FinancialAccounts.AnyAsync(a => a.SpaceId == spaceId && a.Id == accountId, context.Token))
                return new(CatalogOutcome.Missing);

            var entry = new CashEntry(CashOperationKind.Adjustment, accountId, null, null, "Ajuste manual", difference, 0, date, null, reason);
            var operation = CashOperation.Create(spaceId, entry, CashStatus.Realized, date, context.Now, actor, key, context.Hash);
            await ValidateReferencesAsync(context, entry, date, allowArchivedCategory: false);
            await AddPostingAsync(context, CashPosting.Calculate(operation));
            database.CashOperations.Add(operation);
            Audit(context, "saldo_ajustado", operation.Id);
            return CatalogResult.Done(operation.Id);
        }, cancellationToken);
    }

    public Task<CatalogResult> EditAsync(Guid actor, Guid spaceId, Guid id, Guid key, int version, CashEntry entry,
        DateOnly? effective, CancellationToken cancellationToken)
    {
        entry = entry.Normalize();
        return ExecuteAsync(actor, spaceId, key, new { Action = "edit", id, version, Entry = EntryKey(entry), effective }, async context =>
        {
            var original = await FindAsync(spaceId, id, context.Token);
            if (original is null) return new(CatalogOutcome.Missing);
            if (VersionConflict(original, version) is { } conflict) return conflict;
            if (original.Kind is CashOperationKind.Opening or CashOperationKind.Reversal || original.IsInvoiceSettlement() || original.Status == CashStatus.Cancelled)
                return CatalogResult.Invalid("Esta movimentação não admite edição.");

            if (original.Status == CashStatus.Pending)
            {
                if (effective.HasValue) return CatalogResult.Invalid("Use a confirmação para efetivar uma pendência.");
                await ValidateReferencesAsync(context, entry, null, allowArchivedCategory: entry.CategoryId == original.CategoryId);
                Remember(context, original, "edição");
                original.EditPending(entry);
                Audit(context, "movimentacao_editada", original.Id);
                return CatalogResult.Done(original.Id);
            }

            if (await HasCorrectionAsync(spaceId, id, context.Token))
                return CatalogResult.Invalid("Corrija o lançamento substituto vigente.");
            var refunded = await RefundedAsync(spaceId, id, context.Token);
            if (refunded > 0 && (!original.SupportsPartialRefund() ||
                entry.Kind != original.Kind || entry.AccountId != original.AccountId || entry.CategoryId != original.CategoryId ||
                entry.Amount < refunded))
                return CatalogResult.Invalid("Com estornos vigentes, a correção precisa preservar tipo, conta, categoria e cobrir o valor já estornado.");

            var replacement = CashOperation.Create(spaceId, entry, CashStatus.Realized, effective,
                context.Now, actor, Guid.NewGuid(), context.Hash, original.Id);
            await ValidateReferencesAsync(context, entry, effective, allowArchivedCategory: entry.CategoryId == original.CategoryId);
            var reversal = original.Reverse(Math.Abs(original.Amount), original.EffectiveDate!.Value, "Correção de lançamento",
                CashRelation.Correction, context.Now, actor, key, context.Hash);
            var originalLines = await PostedLinesAsync(spaceId, id, context.Token);
            await AddPostingAsync(context, CashPosting.Invert(reversal, originalLines).Concat(CashPosting.Calculate(replacement)).ToArray());
            database.CashOperations.AddRange(reversal, replacement);
            Audit(context, "movimentacao_corrigida", original.Id);
            return CatalogResult.Done(replacement.Id);
        }, cancellationToken);
    }

    public Task<CatalogResult> ConfirmAsync(Guid actor, Guid spaceId, Guid id, Guid key, int version, decimal amount,
        DateOnly effective, CancellationToken cancellationToken) =>
        ExecuteAsync(actor, spaceId, key, new { Action = "confirm", id, version, Amount = MoneyKey(amount), effective }, async context =>
        {
            var operation = await FindAsync(spaceId, id, context.Token);
            if (operation is null) return new(CatalogOutcome.Missing);
            if (VersionConflict(operation, version) is { } conflict) return conflict;
            operation.RequirePending();
            await ValidateReferencesAsync(context, operation.ToEntry(), effective, allowArchivedCategory: true);
            Remember(context, operation, "confirmação");
            operation.Confirm(amount, effective);
            await AddPostingAsync(context, CashPosting.Calculate(operation));
            Audit(context, "movimentacao_confirmada", id);
            return CatalogResult.Done(id);
        }, cancellationToken);

    public Task<CatalogResult> CancelAsync(Guid actor, Guid spaceId, Guid id, Guid key, int version,
        CancellationToken cancellationToken) =>
        ExecuteAsync(actor, spaceId, key, new { Action = "cancel", id, version }, async context =>
        {
            var operation = await FindAsync(spaceId, id, context.Token);
            if (operation is null) return new(CatalogOutcome.Missing);
            if (VersionConflict(operation, version) is { } conflict) return conflict;
            operation.RequirePending();
            Remember(context, operation, "cancelamento");
            operation.Cancel();
            Audit(context, "movimentacao_cancelada", id);
            return CatalogResult.Done(id);
        }, cancellationToken);

    public Task<CatalogResult> ReverseAsync(Guid actor, Guid spaceId, Guid id, Guid key, decimal amount, DateOnly effective,
        string reason, CancellationToken cancellationToken)
    {
        reason = reason.Trim();
        return ExecuteAsync(actor, spaceId, key, new { Action = "refund", id, Amount = MoneyKey(amount), effective, reason }, async context =>
        {
            var operation = await FindAsync(spaceId, id, context.Token);
            if (operation is null) return new(CatalogOutcome.Missing);
            if (operation.Status != CashStatus.Realized || operation.Kind == CashOperationKind.Opening || operation.IsInvoiceSettlement() ||
                await HasCorrectionAsync(spaceId, id, context.Token))
                return CatalogResult.Invalid("Esta movimentação não admite estorno.");
            if (effective < operation.EffectiveDate || effective > context.Today)
                return CatalogResult.Invalid("Informe uma data de estorno entre a realização original e hoje.");

            var relation = CashRelation.Refund;
            if (operation.Kind == CashOperationKind.Reversal)
            {
                if (operation.Relation != CashRelation.Refund ||
                    await database.CashOperations.AnyAsync(o => o.SpaceId == spaceId && o.RelatedOperationId == id &&
                        o.Relation == CashRelation.UndoRefund, context.Token))
                    return CatalogResult.Invalid("Este estorno não pode ser invertido novamente.");
                relation = CashRelation.UndoRefund;
            }

            var returned = await RefundedAsync(spaceId, id, context.Token);
            var remaining = operation.RemainingRefund(returned);
            if (amount <= 0 || amount > remaining || (!operation.SupportsPartialRefund() && amount != remaining))
                return CatalogResult.Invalid("Informe um valor de estorno válido dentro do saldo ainda estornável.");

            var reversal = operation.Reverse(amount, effective, reason, relation, context.Now, actor, key, context.Hash);
            var lines = await PostedLinesAsync(spaceId, id, context.Token);
            await AddPostingAsync(context, CashPosting.Invert(reversal, lines));
            database.CashOperations.Add(reversal);
            Audit(context, "movimentacao_estornada", reversal.Id);
            return CatalogResult.Done(reversal.Id);
        }, cancellationToken);
    }

    internal Task<decimal> RefundedAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.Database.SqlQuery<decimal>($"""
            WITH RECURSIVE cadeia AS (
                SELECT id, origem_id, vinculo FROM operacao WHERE espaco_id = {spaceId} AND id = {id}
                UNION
                SELECT o.id, o.origem_id, o.vinculo FROM operacao o
                JOIN cadeia c ON o.id = c.origem_id AND c.vinculo = {(int)CashRelation.Replacement}
                WHERE o.espaco_id = {spaceId}
            )
            SELECT coalesce(sum(r.valor), 0) AS "Value"
            FROM operacao r JOIN cadeia c ON r.origem_id = c.id
            WHERE r.espaco_id = {spaceId} AND r.vinculo = {(int)CashRelation.Refund}
              AND NOT EXISTS (SELECT 1 FROM operacao u WHERE u.espaco_id = r.espaco_id
                  AND u.origem_id = r.id AND u.vinculo = {(int)CashRelation.UndoRefund})
            """).SingleAsync(token);

    internal Task<bool> HasCorrectionAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.CashOperations.AnyAsync(o => o.SpaceId == spaceId && o.RelatedOperationId == id && o.Relation == CashRelation.Correction, token);

    private Task<CatalogResult> ExecuteAsync<T>(Guid actor, Guid spaceId, Guid key, T payload,
        Func<CommandContext, Task<CatalogResult>> command, CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (space, now) =>
        {
            if (key == Guid.Empty)
                return CatalogResult.Invalid("Atualize o formulário e tente novamente.");
            var hash = Hash(payload);
            var receipt = await database.CashCommands.AsNoTracking().SingleOrDefaultAsync(
                r => r.SpaceId == spaceId && r.ActorId == actor && r.Key == key, token);
            if (receipt is not null)
                return receipt.Hash == hash ? CatalogResult.Done(receipt.OperationId) : UsedKey();

            var context = new CommandContext(space, actor, now, hash, token);
            var result = await command(context);
            if (result.Outcome == CatalogOutcome.Success)
                database.CashCommands.Add(new CashCommandReceipt(spaceId, actor, key, hash, result.ResourceId!.Value));
            return result;
        }, token);

    private async Task ValidateReferencesAsync(CommandContext context, CashEntry entry, DateOnly? effective, bool allowArchivedCategory)
    {
        await ledger.RequireAccountAsync(context.Space.Id, entry.AccountId, context.Today, effective, context.Token);
        if (entry.DestinationId is { } destination)
            await ledger.RequireAccountAsync(context.Space.Id, destination, context.Today, effective, context.Token);

        if (entry.CategoryId is not { } categoryId) return;
        var category = await database.Categories.AsNoTracking().SingleOrDefaultAsync(c => c.SpaceId == context.Space.Id &&
            c.Id == categoryId, context.Token);
        var kind = entry.Kind == CashOperationKind.Income ? CategoryKind.Income : CategoryKind.Expense;
        if (category is null || category.Kind != kind || (category.ArchivedAt is not null && !allowArchivedCategory))
            throw new CatalogRuleException("Selecione uma categoria ou subcategoria ativa, do mesmo espaço e classificação.");
    }

    private Task AddPostingAsync(CommandContext context, IReadOnlyList<CashMovement> changes) =>
        ledger.AppendAsync(context.Space.Id, context.Actor, context.Today, context.Now, changes, context.Token);

    private Task<CashOperation?> FindAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.CashOperations.SingleOrDefaultAsync(o => o.SpaceId == spaceId && o.Id == id, token);

    private Task<List<CashMovement>> PostedLinesAsync(Guid spaceId, Guid id, CancellationToken token) =>
        database.CashMovements.AsNoTracking().Where(m => m.SpaceId == spaceId && m.OperationId == id).OrderBy(m => m.Line).ToListAsync(token);

    private Task<bool> SimilarExistsAsync(Guid spaceId, CashOperation entry, CancellationToken token) =>
        database.CashOperations.AnyAsync(o => o.SpaceId == spaceId && o.Kind == entry.Kind && o.AccountId == entry.AccountId &&
            o.DestinationId == entry.DestinationId && o.Amount == entry.Amount && o.Status != CashStatus.Cancelled &&
            (o.EffectiveDate ?? o.DueDate) == (entry.EffectiveDate ?? entry.DueDate) &&
            !database.CashOperations.Any(c => c.SpaceId == spaceId && c.RelatedOperationId == o.Id && c.Relation == CashRelation.Correction), token);

    private void Remember(CommandContext context, CashOperation operation, string action) =>
        database.CashRevisions.Add(new CashRevision(operation.SpaceId, operation.Id, operation.Version, context.Actor,
            context.Now, JsonSerializer.Serialize(operation.ToEntry()), action));

    private void Audit(CommandContext context, string action, Guid id) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(context.Space.Id, context.Actor, action, context.Now, id));

    private static CatalogResult? VersionConflict(CashOperation operation, int version) =>
        operation.Version == version ? null : new(CatalogOutcome.Conflict, Error: "A movimentação mudou. Reabra o formulário antes de continuar.");

    private static CatalogResult UsedKey() =>
        new(CatalogOutcome.Conflict, Error: "Esta solicitação já foi usada. Abra um novo formulário.");

    private static object EntryKey(CashEntry entry) => new
    {
        entry.Kind, entry.AccountId, entry.DestinationId, entry.CategoryId, entry.Description,
        Amount = MoneyKey(entry.Amount), Fee = MoneyKey(entry.Fee), entry.Competence, entry.DueDate, entry.Notes
    };

    private static string MoneyKey(decimal amount) => amount.ToString("G29", CultureInfo.InvariantCulture);

    private static string Hash<T>(T request) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));

    private sealed record CommandContext(FinancialSpace Space, Guid Actor, DateTimeOffset Now, string Hash, CancellationToken Token)
    {
        public DateOnly Today => FinancialDates.LocalDate(Now, Space.TimeZone);
    }
}
