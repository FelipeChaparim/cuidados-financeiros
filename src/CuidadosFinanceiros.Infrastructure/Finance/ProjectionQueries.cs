using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed record CashForecastContext(CashOperationKind Kind, Guid? CategoryId, Guid? SeriesId, int? Ordinal, bool Simulated = false);
public sealed record InvoiceForecastContext(bool CanPay, IReadOnlyList<Guid> CategoryIds, decimal Installments,
    IReadOnlyList<CardForecast> RecurringCharges);
public sealed record ProjectedEntry(DateOnly Date, decimal Amount, string Label, Guid? AccountId, bool Invoice,
    decimal RecurringCardAmount = 0, DateOnly? OldestExpectedCardDate = null, Guid? OperationId = null,
    Guid? CardId = null, Guid? InvoiceId = null, decimal DirectPayable = 0, CashForecastContext? Cash = null,
    InvoiceForecastContext? Statement = null)
{
    public decimal Payable => Invoice ? -Amount : DirectPayable;
    public decimal ExpectedIncome => Cash?.Kind == CashOperationKind.Income ? Amount : 0m;
}
public sealed record ProjectionDay(DateOnly Date, decimal Balance, IReadOnlyList<ProjectedEntry> Entries);
public sealed record BalanceProjection(DateOnly Today, DateOnly Through, decimal RealizedBalance, bool ProcessingPending,
    IReadOnlyList<MovementAccount> Accounts, IReadOnlyList<ProjectionDay> Days, IReadOnlyList<ProjectedEntry> Unassigned,
    decimal Reserved = 0, DateOnly? MaterializedThrough = null)
{
    public decimal Available => RealizedBalance - Reserved;
    public IEnumerable<ProjectedEntry> Overdue => Days[0].Entries.Where(entry => entry.Date < Today);
}

public sealed class ProjectionQueries(ApplicationDbContext database, SpaceAccess access, RecurringEngine recurring,
    RecurringQueries forecasts, RecurrenceForecastQueries simulation, CardQueries cards, AccountCatalog accounts,
    TimeProvider clock, ILogger<ProjectionQueries> logger)
{
    public async Task<BalanceProjection?> CalculateAsync(Guid actor, Guid spaceId, Guid[] selection, CancellationToken token, int? months = null)
    {
        if (months is not (null or 3 or 6 or 12)) return null;
        var space = await access.FindAsync(actor, spaceId, token);
        if (space is null) return null;
        var today = FinancialDates.LocalDate(clock.GetUtcNow(), space.TimeZone);
        var through = months is { } horizon ? today.AddMonths(horizon) : recurring.Horizon(today);
        await PrepareAsync(spaceId, through, token);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        if (await access.FindAsync(actor, spaceId, token) is null) return null;
        var balances = await accounts.ListAsync(spaceId, today, token);
        if (selection.Except(balances.Select(a => a.Id)).Any()) return null;
        var position = await cards.ReadPositionAsync(spaceId, token);
        var projection = await ReadAsync(spaceId, today, through, selection, balances, position, token, includeInvoiceDetails: true);
        await transaction.CommitAsync(token);
        return projection;
    }

    internal async Task PrepareAsync(Guid spaceId, DateOnly through, CancellationToken token)
    {
        if (await recurring.Pending(spaceId, through).AnyAsync(token))
        {
            try
            {
                await recurring.ProcessSpaceAsync(spaceId, token);
            }
            catch (Exception error) when (!token.IsCancellationRequested && error is DbUpdateException or NpgsqlException)
            {
                database.ChangeTracker.Clear();
                logger.LogWarning("A atualização de recorrências na projeção foi adiada. Tipo {ErrorType}.", error.GetType().Name);
            }
        }
    }

    internal DateOnly MaterializedThrough(DateOnly today, DateOnly through)
    {
        var configured = recurring.Horizon(today);
        return through < configured ? through : configured;
    }

    internal Task<bool> IsProcessingAsync(Guid space, DateOnly through, CancellationToken token) =>
        recurring.Pending(space, through).AnyAsync(token);

    internal async Task<BalanceProjection> ReadAsync(Guid spaceId, DateOnly today, DateOnly through, Guid[] selection,
        IReadOnlyList<AccountSummary> accounts, CardQueries.Position position, CancellationToken token, bool includeInvoiceDetails = false)
    {
        var materialized = MaterializedThrough(today, through);
        var processing = await IsProcessingAsync(spaceId, materialized, token);
        var selected = accounts.Where(a => selection.Length == 0 || selection.Contains(a.Id)).ToArray();
        var balance = selected.Sum(a => a.Balance);
        var commitments = await ReadCommitmentsAsync(spaceId, today, through, selection, position, includeInvoiceDetails, token);
        var projected = balance;
        var dated = commitments.Entries.ToLookup(entry => entry.Date < today ? today : entry.Date);
        var days = Enumerable.Range(0, through.DayNumber - today.DayNumber + 1).Select(offset =>
        {
            var date = today.AddDays(offset);
            var daily = dated[date].OrderBy(e => e.Date).ThenBy(e => e.Label).ToArray();
            projected += daily.Sum(e => e.Amount);
            return new ProjectionDay(date, projected, daily);
        }).ToArray();
        return new(today, through, balance, processing, accounts.Select(a => new MovementAccount(a.Id, a.Name, a.Archived)).ToArray(),
            days, commitments.Unassigned, selected.Sum(a => a.Reserved), materialized);
    }

    internal async Task<(IReadOnlyList<ProjectedEntry> Entries, IReadOnlyList<ProjectedEntry> Unassigned)> ReadCommitmentsAsync(
        Guid spaceId, DateOnly today, DateOnly through, Guid[] selection, CardQueries.Position position, bool includeInvoiceDetails,
        CancellationToken token, DateOnly? simulateThrough = null)
    {
        var all = selection.Length == 0;
        var cash = await (from operation in database.CashOperations.AsNoTracking()
                          join occurrence in database.RecurrenceOccurrences.AsNoTracking()
                              on new { operation.SpaceId, Id = (Guid?)operation.Id } equals new { occurrence.SpaceId, Id = occurrence.CashId }
                              into linked
                          from occurrence in linked.DefaultIfEmpty()
                          where operation.SpaceId == spaceId && operation.Status == CashStatus.Pending && operation.DueDate <= through &&
                              (all || selection.Contains(operation.AccountId) ||
                                  operation.DestinationId.HasValue && selection.Contains(operation.DestinationId.Value))
                          select new
                          {
                              Due = operation.DueDate!.Value, operation.Id, operation.Kind, operation.AccountId,
                              operation.DestinationId, operation.CategoryId, operation.Amount, operation.Fee, operation.Description,
                              Series = occurrence == null ? (Guid?)null : occurrence.SeriesId,
                              Ordinal = occurrence == null ? (int?)null : occurrence.Ordinal
                          }).ToListAsync(token);
        var entries = new List<ProjectedEntry>();
        foreach (var item in cash)
        {
            var origin = new CashForecastContext(item.Kind, item.CategoryId, item.Series, item.Ordinal);
            if (all || selection.Contains(item.AccountId))
                entries.Add(new(item.Due, item.Kind == CashOperationKind.Income ? item.Amount : -item.Amount - item.Fee,
                    item.Description, item.AccountId, false, OperationId: item.Id,
                    DirectPayable: item.Kind == CashOperationKind.Expense ? item.Amount : item.Fee, Cash: origin));
            if (item.Kind == CashOperationKind.Transfer && item.DestinationId is { } destination &&
                (all || selection.Contains(destination)))
                entries.Add(new(item.Due, item.Amount, item.Description, destination, false, OperationId: item.Id, Cash: origin));
        }
        var simulated = await simulation.ReadAsync(spaceId, today, simulateThrough is { } cap && cap < through ? cap : through, token);
        foreach (var item in simulated)
        {
            if (item.Rule.AccountId is not { } account || (!all && !selection.Contains(account))) continue;
            var incoming = item.Kind == RecurrenceKind.Income;
            var amount = item.Rule.Amount;
            var origin = new CashForecastContext(incoming ? CashOperationKind.Income : CashOperationKind.Expense,
                item.Rule.CategoryId, item.SeriesId, item.Ordinal, Simulated: true);
            entries.Add(new(item.Date, incoming ? amount : -amount, item.Rule.Description, account, false,
                DirectPayable: incoming ? 0 : amount, Cash: origin));
        }

        var invoiceEntries = await ReadInvoiceCommitmentsAsync(spaceId, today, through, position, simulated, includeInvoiceDetails, token);
        entries.AddRange(invoiceEntries.Where(entry => all || entry.AccountId is { } id && selection.Contains(id)));
        return (entries, invoiceEntries.Where(entry => entry.AccountId == null).OrderBy(entry => entry.Date).ToArray());
    }

    internal async Task<IReadOnlyList<ProjectedEntry>> ReadInvoiceCommitmentsAsync(Guid spaceId, DateOnly today, DateOnly through,
        CardQueries.Position position, IReadOnlyList<SimulatedOccurrence> simulated, bool includeInvoiceDetails, CancellationToken token)
    {
        if (position.Cards.Count == 0) return [];
        var statementsInRange = position.Invoices.Where(s => s.Due <= through).ToArray();
        var statements = statementsInRange.ToLookup(i => i.CardId);
        var components = includeInvoiceDetails
            ? await cards.InvoiceComponentsAsync(spaceId, statementsInRange.Select(s => s.Id).ToArray(), token)
            : Array.Empty<CardQueries.InvoiceComponent>().ToLookup(item => item.InvoiceId);
        var cardForecasts = await ProjectedCardChargesAsync(spaceId, today, through, position, simulated, token);
        var forecastsByCard = cardForecasts.Where(f => f.Cycle.Due <= through).ToLookup(f => f.CardId);
        var entries = new List<ProjectedEntry>();
        foreach (var overview in position.Cards)
        {
            var card = overview.Card;
            var expected = forecastsByCard[card.Id].GroupBy(f => f.Cycle.Close).ToDictionary(f => f.Key);
            var invoices = statements[card.Id].ToDictionary(s => s.Close);
            var carry = 0m;
            foreach (var closing in invoices.Keys.Union(expected.Keys).Order())
            {
                var invoice = invoices.GetValueOrDefault(closing);
                var estimate = expected.GetValueOrDefault(closing);
                var estimated = estimate?.Sum(f => f.Amount) ?? 0;
                var due = invoice?.Due ?? estimate!.First().Cycle.Due;
                var account = invoice is null ? card.DefaultAccountId : invoice.SuggestedAccountId;
                var total = invoice?.Closed == true ? invoice.Total : (invoice?.Total ?? 0) + estimated + carry;
                if (invoice?.Closed != true) carry = Math.Min(total, 0);
                if (total <= 0) continue;
                var lines = invoice is null ? [] : components[invoice.Id].ToArray();
                var breakdown = includeInvoiceDetails
                    ? new InvoiceForecastContext(invoice is not null && invoice.Close < today && invoice.Total > 0,
                        lines.Select(line => line.CategoryId).Concat(estimate?.Select(e => e.CategoryId) ?? []).Distinct().ToArray(),
                        lines.Sum(line => line.Installments), estimate?.OrderBy(e => e.ExpectedDate).ThenBy(e => e.Description).ToArray() ?? [])
                    : null;
                entries.Add(new(due, -total, $"Fatura de {card.Name}", account, true, estimated,
                    estimate?.Min(f => f.ExpectedDate), CardId: card.Id, InvoiceId: invoice?.Id, Statement: breakdown));
            }
        }

        return entries;
    }

    internal async Task<IReadOnlyList<CardForecast>> ProjectedCardChargesAsync(Guid space, DateOnly today, DateOnly through,
        CardQueries.Position position, IReadOnlyList<SimulatedOccurrence> simulated, CancellationToken token)
    {
        if (position.Cards.Count == 0) return [];
        var existing = await forecasts.CardForecastsAsync(space, null, today, through, token);
        var cardsById = position.Cards.ToDictionary(c => c.Card.Id, c => c.Card);
        var virtualCharges = simulated.Where(item => item.Rule.CardId.HasValue && cardsById.ContainsKey(item.Rule.CardId.Value))
            .Select(item =>
            {
                var card = cardsById[item.Rule.CardId!.Value];
                return new CardForecast(card.Id, item.SeriesId, item.Ordinal, item.Date, item.Rule.Description,
                    item.Rule.Amount, card.Cycle(item.Date), item.Rule.CategoryId, Simulated: true);
            });
        return existing.Concat(virtualCharges).ToArray();
    }
}
