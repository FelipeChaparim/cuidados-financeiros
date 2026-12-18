using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class RecurringOptions
{
    public const string Section = "Recorrencias";
    public int HorizonDays { get; set; } = 90;
    public int PollMinutes { get; set; } = 5;
}

public sealed class RecurringEngine(ApplicationDbContext database, CatalogWrites writes, CardEngine cards,
    TimeProvider clock, IOptions<RecurringOptions> options)
{
    internal const int BatchSize = 128;

    public Task<CatalogResult> CreateAsync(Guid actor, Guid spaceId, Guid key, RecurrenceInput input, CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (space, now) =>
        {
            if (key == Guid.Empty) return CatalogResult.Invalid("Atualize o formulário e tente novamente.");
            input = input.Normalize();
            var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                input.Kind, input.Subscription, input.Description, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture),
                input.CategoryId, input.AccountId, input.CardId, input.Schedule
            })));
            var existing = await SeriesAsync(spaceId, key, token);
            if (existing is not null)
                return existing.ActorId == actor && existing.RequestHash == hash ? CatalogResult.Done(key) :
                    Conflict("Esta solicitação já foi usada com outros dados.");

            await ValidateAsync(spaceId, input, token);
            var series = new RecurringSeries(spaceId, key, actor, input.Kind, hash) { NextDate = input.Schedule.Start };
            var revision = new RecurrenceRevision(series, actor, 0, input);
            database.AddRange(series, revision);
            var today = FinancialDates.LocalDate(now, space.TimeZone);
            await GenerateAsync(series, [revision], Horizon(today), now, token);
            Audit(spaceId, actor, "recorrencia_criada", key, now);
            return CatalogResult.Done(key);
        }, token);

    public Task<CatalogResult> EditFutureAsync(Guid actor, Guid spaceId, Guid id, int from, int version,
        RecurrenceInput input, CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (space, now) =>
        {
            var series = await SeriesAsync(spaceId, id, token);
            if (series is null) return new(CatalogOutcome.Missing);
            if (series.Version != version) return Conflict("A série mudou. Reabra o formulário.");
            if (series.State == RecurrenceState.Cancelled) return CatalogResult.Invalid("A série foi encerrada.");
            var today = FinancialDates.LocalDate(now, space.TimeZone);
            var revisions = await RevisionsAsync(series, token);
            if (input.Kind != series.Kind || from < 0 ||
                (from > series.NextOrdinal && (DateAt(revisions, from) is null ||
                    !await Occurrences(series).AnyAsync(o => o.Ordinal == from, token))) ||
                DateAt(revisions, from) < today || input.Schedule.Start < today ||
                (from > 0 && DateAt(revisions, from - 1) >= input.Schedule.Start))
                return CatalogResult.Invalid("Escolha uma sequência futura e uma data posterior à ocorrência anterior.");

            input = input.Normalize();
            await ValidateAsync(spaceId, input, token);
            var previous = RevisionAt(revisions, from);
            if (DateAt(revisions, from) == input.Schedule.Start && input.Schedule.Frequency == previous.Frequency &&
                input.Schedule.Interval == previous.Interval)
                input = input with { Schedule = input.Schedule with { AnchorDay = previous.AnchorDay ?? previous.Start.Day } };
            series.Version++;
            foreach (var old in revisions.Where(r => r.FromOrdinal >= from))
                old.RestatedAtVersion = series.Version;
            if (revisions.Any(r => r.FromOrdinal == from))
                await database.SaveChangesAsync(token);
            var revision = new RecurrenceRevision(series, actor, from, input);
            database.Add(revision);
            var updatedPlan = revisions.Where(r => r.RestatedAtVersion is null).Append(revision).ToArray();
            var future = await Occurrences(series).Where(o => o.Ordinal >= from).ToListAsync(token);
            var operations = await CashByOccurrenceAsync(future, spaceId, token);
            var horizon = Horizon(today);
            foreach (var occurrence in future)
            {
                var date = DateAt(updatedPlan, occurrence.Ordinal);
                Sync(series, occurrence, revision, date <= horizon ? date : null,
                    operations.GetValueOrDefault(occurrence.Ordinal), actor, now);
            }

            series.NextOrdinal = Math.Min(series.NextOrdinal, from);
            series.NextDate = DateAt(updatedPlan, series.NextOrdinal);
            await database.SaveChangesAsync(token);
            await GenerateAsync(series, updatedPlan, horizon, now, token);
            Audit(spaceId, actor, "recorrencia_futuras_editadas", id, now);
            return CatalogResult.Done(id);
        }, token);

    public Task<CatalogResult> ChangeStateAsync(Guid actor, Guid spaceId, Guid id, int version, RecurrenceState target,
        CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (space, now) =>
        {
            var series = await SeriesAsync(spaceId, id, token);
            if (series is null) return new(CatalogOutcome.Missing);
            if (series.State == target && (series.Version == version || series.Version - 1 == version))
                return CatalogResult.Done(id);
            if (series.Version != version) return Conflict("A série mudou. Atualize a página.");
            if (!Enum.IsDefined(target) || series.State == RecurrenceState.Cancelled)
                return CatalogResult.Invalid("A transição da série é inválida.");

            var revisions = await RevisionsAsync(series, token);
            var today = FinancialDates.LocalDate(now, space.TimeZone);
            var horizon = Horizon(today);
            var cutoff = series.StoppedFrom ?? today;
            var changed = await Occurrences(series).Where(o => o.ScheduledDate >= cutoff).ToListAsync(token);
            var operations = await CashByOccurrenceAsync(changed, spaceId, token);
            series.State = target;
            series.StoppedFrom = target == RecurrenceState.Active ? null : cutoff;
            series.Version++;

            foreach (var occurrence in changed)
            {
                var revision = RevisionAt(revisions, occurrence.Ordinal);
                var date = DateAt(revisions, occurrence.Ordinal);
                Sync(series, occurrence, revision, date <= horizon ? date : null,
                    operations.GetValueOrDefault(occurrence.Ordinal), actor, now);
            }
            await database.SaveChangesAsync(token);
            await GenerateAsync(series, revisions, horizon, now, token);
            Audit(spaceId, actor, target switch
            {
                RecurrenceState.Paused => "recorrencia_pausada",
                RecurrenceState.Cancelled => "recorrencia_cancelada",
                _ => "recorrencia_reativada"
            }, id, now);
            return CatalogResult.Done(id);
        }, token);

    public Task<CatalogResult> EditOccurrenceAsync(Guid actor, Guid spaceId, Guid id, int ordinal, int version,
        decimal amount, DateOnly date, bool skip, CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (_, now) =>
        {
            var occurrence = await FindOccurrenceAsync(spaceId, id, ordinal, token);
            if (occurrence is null) return new(CatalogOutcome.Missing);
            if (occurrence.Version != version) return Conflict("A ocorrência mudou. Reabra o formulário.");
            var cash = await CashAsync(occurrence, token);
            if (occurrence.Suppressed || occurrence.Skipped || occurrence.PurchaseId is not null ||
                cash is not null && (cash.Status != CashStatus.Pending || cash.Version != occurrence.CashVersion))
                return CatalogResult.Invalid("A previsão está indisponível ou já foi alterada em Movimentações.");

            if (!skip && (!FinancialAmount.IsValid(amount) || amount <= 0 || date == default))
                return CatalogResult.Invalid("Informe uma data válida e um valor positivo com até duas casas decimais.");

            occurrence.Manual = true;
            occurrence.Skipped = skip;
            occurrence.Version++;
            if (!skip)
            {
                occurrence.Amount = amount;
                occurrence.ExpectedDate = date;
            }
            if (cash is not null)
            {
                Remember(cash, actor, now, skip ? "pular_recorrencia" : "editar_recorrencia");
                if (skip) cash.Cancel();
                else cash.EditPending(cash.ToEntry() with { Amount = amount, Competence = date, DueDate = date });
                occurrence.CashVersion = cash.Version;
            }
            Audit(spaceId, actor, skip ? "recorrencia_pulada" : "recorrencia_ocorrencia_editada", id, now);
            return CatalogResult.Done(id);
        }, token);

    public Task<CatalogResult> ConfirmCardAsync(Guid actor, Guid spaceId, Guid id, int ordinal, int version,
        decimal amount, DateOnly date, CancellationToken token) =>
        writes.RunAsync(actor, spaceId, async (space, now) =>
        {
            var occurrence = await FindOccurrenceAsync(spaceId, id, ordinal, token);
            if (occurrence is null) return new(CatalogOutcome.Missing);
            if (occurrence.PurchaseId is { } existing)
            {
                var match = await database.CardPurchases.AnyAsync(p => p.SpaceId == spaceId && p.Id == existing &&
                    p.PurchaseDate == date && p.Total == amount, token);
                return match ? CatalogResult.Done(existing) : Conflict("A ocorrência já foi confirmada.");
            }
            if (occurrence.Version != version) return Conflict("A ocorrência mudou. Reabra o formulário.");
            if (occurrence.Suppressed || occurrence.Skipped || occurrence.CashId is not null)
                return CatalogResult.Invalid("Somente uma previsão ativa de cartão pode ser confirmada aqui.");

            var revision = await database.RecurrenceRevisions.SingleAsync(r => r.SpaceId == spaceId && r.SeriesId == id &&
                r.Id == occurrence.RevisionId, token);
            if (revision.CardId is not { } card) return CatalogResult.Invalid("A ocorrência não pertence a um cartão.");
            var result = await cards.RecordPurchaseAsync(space, now, actor, card,
                new PurchaseInput(revision.CategoryId, revision.Description, date, amount, 1), token);
            if (result.Outcome == CatalogOutcome.Success)
            {
                occurrence.PurchaseId = result.ResourceId;
                occurrence.Version++;
            }
            return result;
        }, token);

    public async Task ProcessSpaceAsync(Guid spaceId, CancellationToken token)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var space = await database.FinancialSpaces.FromSqlInterpolated(
            $"""SELECT * FROM espaco_financeiro WHERE id = {spaceId} FOR UPDATE""").AsNoTracking().SingleOrDefaultAsync(token);
        if (space is null) return;
        var now = clock.GetUtcNow();
        var horizon = Horizon(FinancialDates.LocalDate(now, space.TimeZone));
        var pending = await Pending(spaceId, horizon)
            .OrderBy(s => s.LastProcessedAt ?? DateTimeOffset.UnixEpoch).ThenBy(s => s.NextDate).ThenBy(s => s.Id)
            .Take(16).ToListAsync(token);
        foreach (var series in pending)
            await GenerateAsync(series, await RevisionsAsync(series, token), horizon, now, token);
        await database.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        database.ChangeTracker.Clear();
    }

    public DateOnly Horizon(DateOnly today) => today.AddDays(options.Value.HorizonDays);

    internal IQueryable<RecurringSeries> Pending(Guid spaceId, DateOnly through) =>
        database.RecurringSeries.Where(s => s.SpaceId == spaceId && s.NextDate <= through &&
            (s.StoppedFrom == null || s.NextDate < s.StoppedFrom));

    private async Task GenerateAsync(RecurringSeries series, IReadOnlyList<RecurrenceRevision> revisions,
        DateOnly through, DateTimeOffset now, CancellationToken token)
    {
        if (series.NextDate is not { } next || next > through || next >= series.StoppedFrom) return;
        series.LastProcessedAt = now;
        var from = series.NextOrdinal;
        var saved = await Occurrences(series).Where(o => o.Ordinal >= from && o.Ordinal < from + BatchSize)
            .ToDictionaryAsync(o => o.Ordinal, token);
        var operations = await CashByOccurrenceAsync(saved.Values, series.SpaceId, token);
        for (var count = 0; count < BatchSize && series.NextDate is { } date && date <= through &&
            (series.StoppedFrom is null || date < series.StoppedFrom); count++)
        {
            var ordinal = series.NextOrdinal++;
            if (!saved.TryGetValue(ordinal, out var occurrence))
            {
                occurrence = new RecurrenceOccurrence(series, ordinal);
                database.Add(occurrence);
            }
            var revision = RevisionAt(revisions, ordinal);
            Sync(series, occurrence, revision, date, operations.GetValueOrDefault(ordinal), revision.ActorId, now);
            series.NextDate = DateAt(revisions, series.NextOrdinal);
        }
    }

    private void Sync(RecurringSeries series, RecurrenceOccurrence occurrence, RecurrenceRevision revision,
        DateOnly? date, CashOperation? cash, Guid actor, DateTimeOffset now)
    {
        if (occurrence.Manual || occurrence.PurchaseId is not null ||
            cash is not null && (cash.Version != occurrence.CashVersion || cash.Status == CashStatus.Realized))
            return;

        var suppress = date is null || date >= series.StoppedFrom;
        if (suppress)
        {
            if (occurrence.Suppressed) return;
            occurrence.Suppressed = true;
            occurrence.Version++;
            if (cash?.Status == CashStatus.Pending)
            {
                Remember(cash, actor, now, "suspender_recorrencia");
                cash.Cancel();
                occurrence.CashVersion = cash.Version;
            }
            return;
        }

        var due = date!.Value;
        if (!occurrence.Suppressed && occurrence.RevisionId == revision.Id && occurrence.ScheduledDate == due)
            return;
        occurrence.Suppressed = false;
        occurrence.RevisionId = revision.Id;
        occurrence.ScheduledDate = due;
        occurrence.ExpectedDate = due;
        occurrence.Amount = revision.Amount;
        occurrence.Version++;

        if (revision.AccountId is not { } account) return;
        var entry = new CashEntry(series.Kind == RecurrenceKind.Income ? CashOperationKind.Income : CashOperationKind.Expense,
            account, null, revision.CategoryId, revision.Description, revision.Amount, 0, due, due, null);
        if (cash is null)
        {
            cash = CashOperation.Create(series.SpaceId, entry, CashStatus.Pending, null, now, actor, Guid.NewGuid(), series.RequestHash);
            database.Add(cash);
            occurrence.CashId = cash.Id;
        }
        else
        {
            Remember(cash, actor, now, "atualizar_recorrencia");
            if (cash.Status == CashStatus.Cancelled) cash.RestoreRecurringForecast(entry);
            else cash.EditPending(entry);
        }
        occurrence.CashVersion = cash.Version;
    }

    private async Task ValidateAsync(Guid space, RecurrenceInput input, CancellationToken token)
    {
        input.Validate();
        var categoryKind = input.Kind == RecurrenceKind.Income ? CategoryKind.Income : CategoryKind.Expense;
        if (!await database.Categories.AnyAsync(c => c.SpaceId == space && c.Id == input.CategoryId &&
            c.Kind == categoryKind && c.ArchivedAt == null, token))
            throw new CatalogRuleException("Selecione uma categoria ativa deste espaço e compatível com o lançamento.");
        if (input.AccountId is { } account && !await database.FinancialAccounts.AnyAsync(a =>
                a.SpaceId == space && a.Id == account && a.ArchivedAt == null, token))
            throw new CatalogRuleException("Selecione uma conta ativa deste espaço.");
        if (input.CardId is { } card && !await database.CreditCards.AnyAsync(c => c.SpaceId == space && c.Id == card, token))
            throw new CatalogRuleException("Selecione um cartão deste espaço.");
    }

    private Task<RecurringSeries?> SeriesAsync(Guid space, Guid id, CancellationToken token) =>
        database.RecurringSeries.SingleOrDefaultAsync(s => s.SpaceId == space && s.Id == id, token);
    private IQueryable<RecurrenceOccurrence> Occurrences(RecurringSeries series) =>
        database.RecurrenceOccurrences.Where(o => o.SpaceId == series.SpaceId && o.SeriesId == series.Id);
    private Task<RecurrenceOccurrence?> FindOccurrenceAsync(Guid space, Guid id, int ordinal, CancellationToken token) =>
        database.RecurrenceOccurrences.SingleOrDefaultAsync(o => o.SpaceId == space && o.SeriesId == id && o.Ordinal == ordinal, token);
    private Task<CashOperation?> CashAsync(RecurrenceOccurrence occurrence, CancellationToken token) =>
        database.CashOperations.SingleOrDefaultAsync(c => c.SpaceId == occurrence.SpaceId && c.Id == occurrence.CashId, token);
    private Task<List<RecurrenceRevision>> RevisionsAsync(RecurringSeries series, CancellationToken token) =>
        database.RecurrenceRevisions.Where(r => r.SpaceId == series.SpaceId && r.SeriesId == series.Id &&
            r.RestatedAtVersion == null).OrderBy(r => r.FromOrdinal).ToListAsync(token);

    private async Task<Dictionary<int, CashOperation>> CashByOccurrenceAsync(IEnumerable<RecurrenceOccurrence> occurrences,
        Guid spaceId, CancellationToken token)
    {
        var links = occurrences.Where(o => o.CashId != null).ToDictionary(o => o.CashId!.Value, o => o.Ordinal);
        return await database.CashOperations.Where(c => c.SpaceId == spaceId && links.Keys.Contains(c.Id))
            .ToDictionaryAsync(c => links[c.Id], token);
    }

    internal static RecurrenceRevision RevisionAt(IReadOnlyList<RecurrenceRevision> revisions, int ordinal) =>
        revisions.Last(r => r.FromOrdinal <= ordinal);

    internal static DateOnly? DateAt(IReadOnlyList<RecurrenceRevision> revisions, int ordinal)
    {
        var revision = RevisionAt(revisions, ordinal);
        return revision.Schedule().DateAt(ordinal - revision.FromOrdinal);
    }

    private void Remember(CashOperation cash, Guid actor, DateTimeOffset now, string action) =>
        database.CashRevisions.Add(new CashRevision(cash.SpaceId, cash.Id, cash.Version, actor,
            now, JsonSerializer.Serialize(cash.ToEntry()), action));
    private void Audit(Guid space, Guid actor, string action, Guid id, DateTimeOffset now) =>
        database.SpaceAuditEvents.Add(SpaceAuditEvent.Record(space, actor, action, now, id));
    private static CatalogResult Conflict(string message) => new(CatalogOutcome.Conflict, Error: message);
}
