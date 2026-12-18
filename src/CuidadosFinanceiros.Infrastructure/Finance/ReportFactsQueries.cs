using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class ReportFactsQueries(ApplicationDbContext database, CompetenceQueries competence, CardQueries cards,
    ProjectionQueries projection, RecurrenceForecastQueries simulations)
{
    internal const int Limit = 75_000;
    internal static CatalogRuleException TooMany() =>
        new("O intervalo tem mais de 75 mil registros. Reduza o período ou aplique mais filtros.");

    internal async Task<(ReportFact[] Facts, ReportInstallment[] Installments)> ReadAsync(Guid space, DateOnly today,
        ReportFilter filter, Guid[]? categoryIds, IReadOnlyList<CategorySummary> categories, CancellationToken token)
    {
        var from = filter.From!.Value;
        var through = filter.To!.Value;
        var cashBasis = filter.Basis == AccountingBasis.Cash;
        var categoriesById = categories.ToDictionary(c => c.Id, c => c.Kind);
        var result = new List<ReportFact>();

        if (filter.Status is null or CashStatus.Realized)
            result.AddRange(await PostedAsync(space, today, filter, categoryIds, categoriesById, token));
        if (filter.CardId is null && filter.Status is not CashStatus.Realized)
            result.AddRange(await CashPlansAsync(space, filter, categoryIds, categoriesById, token));
        if (cashBasis && categoryIds is null && filter.Status is null && filter.Kind is (null or CashOperationKind.InvoicePayment))
        {
            var settled = await cards.Settlements(space).Where(s => s.UndoId == null && s.Due >= from && s.Due <= through &&
                (filter.AccountId == null || filter.AccountId == s.AccountId) && (filter.CardId == null || filter.CardId == s.CardId))
                .Take(Limit + 1).ToListAsync(token);
            result.AddRange(settled.Select(s => new ReportFact(s.Due, "Vencimento original da fatura",
                ReportScenario.Original, CashOperationKind.InvoicePayment, s.AccountId, s.CardId, null, ReportDirection.Expense, -s.Amount)));
        }

        var cardRows = await CardRowsAsync(space, filter, categoryIds, token);
        if (!cashBasis)
            result.AddRange(cardRows.Select(item => new ReportFact(item.Due, item.Description,
                item.Cancelled ? ReportScenario.Cancelled : ReportScenario.Actual, item.Kind, item.AccountId, item.CardId,
                item.CategoryId, ReportDirection.Expense, -item.Amount, item.Recurring)));
        if (filter.Status is null or CashStatus.Pending)
        {
            var horizon = today.AddMonths(12);
            var simulationThrough = through < horizon ? through : horizon;
            var planned = await simulations.ReadAsync(space, today, simulationThrough, token);
            if (filter.CardId is null)
            {
                result.AddRange(planned.Where(item => item.Rule.AccountId.HasValue && item.Date >= from &&
                    (filter.AccountId == null || item.Rule.AccountId == filter.AccountId) &&
                    (categoryIds == null || categoryIds.Contains(item.Rule.CategoryId)))
                    .Select(item =>
                    {
                        var income = item.Kind == RecurrenceKind.Income;
                        return new ReportFact(item.Date, item.Rule.Description, ReportScenario.Pending,
                            income ? CashOperationKind.Income : CashOperationKind.Expense, item.Rule.AccountId, null,
                            item.Rule.CategoryId, income ? ReportDirection.Income : ReportDirection.Expense,
                            income ? item.Rule.Amount : -item.Rule.Amount, true);
                    }).Where(item => filter.Kind == null || filter.Kind == item.Kind));
            }
            if (cashBasis && categoryIds is null && filter.Kind is (null or CashOperationKind.InvoicePayment))
            {
                var position = await cards.ReadPositionAsync(space, token);
                var invoices = await projection.ReadInvoiceCommitmentsAsync(space, today, through, position, planned,
                    includeInvoiceDetails: false, token);
                result.AddRange(invoices.Where(entry => entry.Date >= from &&
                    (filter.AccountId == null || entry.AccountId == filter.AccountId) && (filter.CardId == null || entry.CardId == filter.CardId))
                    .Select(entry => new ReportFact(entry.Date, entry.Label, ReportScenario.Pending, CashOperationKind.InvoicePayment,
                        entry.AccountId, entry.CardId, null, ReportDirection.Expense, entry.Amount)));
            }
            else if (!cashBasis && filter.Kind is (null or CashOperationKind.Expense))
            {
                var position = await cards.ReadPositionAsync(space, token);
                var forecasts = await projection.ProjectedCardChargesAsync(space, today, through, position, planned, token);
                var defaults = position.Cards.ToDictionary(row => row.Card.Id, row => row.Card.DefaultAccountId);
                var cycles = position.Invoices.ToDictionary(i => (i.CardId, i.Close));
                foreach (var forecast in forecasts.Where(f => f.Cycle.Due >= from && f.Cycle.Due <= through &&
                    (filter.CardId == null || f.CardId == filter.CardId) && (categoryIds == null || categoryIds.Contains(f.CategoryId))))
                {
                    var account = cycles.TryGetValue((forecast.CardId, forecast.Cycle.Close), out var invoice)
                        ? invoice.SuggestedAccountId : defaults[forecast.CardId];
                    if (filter.AccountId is null || account == filter.AccountId)
                        result.Add(new(forecast.Cycle.Due, forecast.Description, ReportScenario.Pending, CashOperationKind.Expense,
                            account, forecast.CardId, forecast.CategoryId, ReportDirection.Expense, -forecast.Amount, true));
                }
            }
        }

        if (result.Count > Limit) throw TooMany();
        var splits = cardRows.Where(row => row.Number.HasValue && row.Count > 1).Select(row => new ReportInstallment(
            row.CardId, row.AccountId, row.CategoryId, row.Description, row.PurchaseDate, row.Due,
            row.Number!.Value, row.Count, row.Amount, row.Cancelled, row.Paid)).ToArray();
        return (result.OrderByDescending(row => row.Date).ThenBy(row => row.Scenario).ThenBy(row => row.Description, StringComparer.Ordinal)
            .ThenBy(row => row.Amount).ToArray(), splits);
    }

    private async Task<ReportFact[]> PostedAsync(Guid space, DateOnly today, ReportFilter filter, Guid[]? categories,
        IReadOnlyDictionary<Guid, CategoryKind> categoryKinds, CancellationToken token)
    {
        var cashBasis = filter.Basis == AccountingBasis.Cash;
        var postings = competence.CashPostings(space, today);
        if (!cashBasis) postings = postings.Where(row => row.Economic && filter.CardId == null);

        var scoped = from row in postings
                     let date = cashBasis ? row.Movement.EffectiveDate : row.Operation.Competence
                     let category = row.Economic ? row.Operation.CategoryId : null
                     let card = cards.Settlements(space).Where(s => row.Operation.Id == s.PaymentId || row.Operation.Id == s.UndoId)
                         .Select(s => (Guid?)s.CardId).FirstOrDefault()
                     where date >= filter.From && date <= filter.To &&
                         (filter.AccountId == null || row.Movement.AccountId == filter.AccountId) &&
                         (filter.CardId == null || card == filter.CardId) &&
                         (categories == null || category.HasValue && categories.Contains(category.Value)) &&
                         (filter.Kind == null || row.Operation.Kind == filter.Kind)
                     orderby date descending, row.Operation.Id, row.Movement.Line
                     select new
                     {
                         Date = date, row.Operation.Id, row.Operation.Description, row.Operation.Kind, row.Operation.DestinationId,
                         row.Movement.AccountId, row.Movement.Line, row.Movement.Amount, Category = category, Card = card
                     };
        var data = await scoped.Take(Limit + 1).ToListAsync(token);
        if (data.Count > Limit) throw TooMany();
        var fixedIds = await RecurringCashIdsAsync(space, data.Where(row => row.Category != null).Select(row => row.Id), token);
        return data.Select(row =>
        {
            var toll = row.DestinationId != null && row.Line == 3;
            var cardSettlement = row.Kind is CashOperationKind.InvoicePayment or CashOperationKind.InvoicePaymentUndo;
            var direction = cardSettlement ? ReportDirection.Expense : Direction(row.Category, categoryKinds);
            return new ReportFact(row.Date, toll ? $"{row.Description} · Tarifa" : row.Description, ReportScenario.Actual,
                row.Kind, row.AccountId, row.Card, row.Category, direction, row.Amount,
                direction == ReportDirection.Expense && !cardSettlement ? fixedIds.Contains(row.Id) : null);
        }).ToArray();
    }

    private async Task<ReportFact[]> CashPlansAsync(Guid space, ReportFilter filter, Guid[]? categoryIds,
        IReadOnlyDictionary<Guid, CategoryKind> categoryKinds, CancellationToken token)
    {
        var cashBasis = filter.Basis == AccountingBasis.Cash;
        var operations = database.CashOperations.AsNoTracking().Where(o => o.SpaceId == space &&
            (filter.Kind == null || o.Kind == filter.Kind) &&
            (categoryIds == null || o.CategoryId.HasValue && categoryIds.Contains(o.CategoryId.Value)));
        var rows = await (from o in operations
                          let original = o.Status == CashStatus.Realized
                          let date = cashBasis ? (original ? o.OriginalDueDate : o.DueDate)
                              : (original ? o.OriginalCompetence : o.Competence)
                          where date >= filter.From && date <= filter.To &&
                              (filter.AccountId == null || o.AccountId == filter.AccountId || o.DestinationId == filter.AccountId) &&
                              (filter.Status == null || o.Status == filter.Status) &&
                              (!original || o.OriginalExpectedAmount != null &&
                                  (o.Kind == CashOperationKind.Income || o.Kind == CashOperationKind.Expense)) &&
                              (cashBasis || o.CategoryId != null)
                          orderby date descending, o.Id
                          select new { Date = date!.Value, o.Id, o.Description, o.Kind, o.Status, o.AccountId, o.DestinationId,
                              o.CategoryId, Value = original ? o.OriginalExpectedAmount!.Value : o.Amount, o.Fee })
                          .Take(Limit + 1).ToListAsync(token);
        if (rows.Count > Limit) throw TooMany();
        var fixedIds = await RecurringCashIdsAsync(space, rows.Where(row => row.CategoryId != null).Select(row => row.Id), token);
        var result = new List<ReportFact>();
        foreach (var row in rows)
        {
            var scenario = row.Status == CashStatus.Realized ? ReportScenario.Original :
                row.Status == CashStatus.Cancelled ? ReportScenario.Cancelled : ReportScenario.Pending;
            if (row.Kind == CashOperationKind.Transfer)
            {
                if (!cashBasis || categoryIds != null) // The competence view and category filters retain the fee only.
                {
                    if (row.Fee > 0 && (filter.AccountId == null || filter.AccountId == row.AccountId))
                        result.Add(new(row.Date, $"{row.Description} · Tarifa", scenario, row.Kind, row.AccountId, null,
                            row.CategoryId, ReportDirection.Expense, -row.Fee, false));
                    continue;
                }
                if (filter.AccountId == null || filter.AccountId == row.AccountId)
                {
                    result.Add(new(row.Date, row.Description, scenario, row.Kind, row.AccountId, null, null, ReportDirection.None, -row.Value));
                    if (row.Fee > 0)
                        result.Add(new(row.Date, $"{row.Description} · Tarifa", scenario, row.Kind, row.AccountId, null,
                            row.CategoryId, ReportDirection.Expense, -row.Fee, false));
                }
                if (filter.AccountId == null || filter.AccountId == row.DestinationId)
                    result.Add(new(row.Date, row.Description, scenario, row.Kind, row.DestinationId, null, null, ReportDirection.None, row.Value));
                continue;
            }
            var direction = Direction(row.CategoryId, categoryKinds);
            result.Add(new(row.Date, row.Description, scenario, row.Kind, row.AccountId, null, row.CategoryId,
                direction, row.Kind == CashOperationKind.Expense ? -row.Value : row.Value,
                direction == ReportDirection.Expense ? fixedIds.Contains(row.Id) : null));
        }
        return result.ToArray();
    }

    private async Task<List<CardRow>> CardRowsAsync(Guid space, ReportFilter filter, Guid[]? categories, CancellationToken token)
    {
        if (filter.Status == CashStatus.Pending || filter.Kind is not (null or CashOperationKind.Expense or CashOperationKind.Reversal))
            return [];
        var rows = await (from line in cards.FinancialItems(space)
                          join account in cards.InvoiceAccounts(space) on line.Invoice.Id equals account.InvoiceId
                          let cancelled = line.Item.CancelledAt != null
                          let kind = line.Item.Kind == InvoiceItemKind.Refund ? CashOperationKind.Reversal : CashOperationKind.Expense
                          where line.Invoice.DueDate >= filter.From && line.Invoice.DueDate <= filter.To &&
                              (filter.AccountId == null || account.AccountId == filter.AccountId) &&
                              (filter.CardId == null || line.Invoice.CardId == filter.CardId) &&
                              (categories == null || line.Item.CategoryId.HasValue && categories.Contains(line.Item.CategoryId!.Value)) &&
                              (filter.Status == null || (cancelled ? CashStatus.Cancelled : CashStatus.Realized) == filter.Status) &&
                              (filter.Kind == null || kind == filter.Kind)
                          orderby line.Invoice.DueDate, line.Purchase.PurchaseDate, line.Purchase.Id, line.Item.InstallmentNumber
                          select new CardRow(line.Invoice.DueDate, line.Purchase.PurchaseDate, line.Purchase.Description,
                              account.AccountId, line.Invoice.CardId, line.Item.CategoryId!.Value, kind, line.Item.Amount, cancelled, account.Paid,
                              line.Item.InstallmentNumber, line.Purchase.InstallmentCount,
                              database.RecurrenceOccurrences.Any(o => o.SpaceId == space && o.PurchaseId == line.Purchase.Id)))
                              .Take(Limit + 1).ToListAsync(token);
        if (rows.Count > Limit) throw TooMany();
        return rows;
    }

    private async Task<HashSet<Guid>> RecurringCashIdsAsync(Guid space, IEnumerable<Guid> candidates, CancellationToken token)
    {
        var ids = candidates.Distinct().ToArray();
        if (ids.Length == 0) return [];
        var result = await database.Database.SqlQuery<Guid>($"""
            WITH RECURSIVE series_operations(id) AS (
                SELECT operacao_id FROM ocorrencia_recorrente WHERE espaco_id = {space} AND operacao_id IS NOT NULL
                UNION
                SELECT operation.id FROM operacao operation
                JOIN series_operations base ON operation.origem_id = base.id
                WHERE operation.espaco_id = {space}
            )
            SELECT id AS "Value" FROM series_operations WHERE id = ANY({ids})
            """).ToListAsync(token);
        return result.ToHashSet();
    }

    private static ReportDirection Direction(Guid? category, IReadOnlyDictionary<Guid, CategoryKind> kinds) =>
        category is { } id && kinds.TryGetValue(id, out var kind)
            ? kind == CategoryKind.Income ? ReportDirection.Income : ReportDirection.Expense
            : ReportDirection.None;

    private sealed record CardRow(DateOnly Due, DateOnly PurchaseDate, string Description, Guid? AccountId, Guid CardId,
        Guid CategoryId, CashOperationKind Kind, decimal Amount, bool Cancelled, bool Paid, int? Number, int Count, bool Recurring);
}
