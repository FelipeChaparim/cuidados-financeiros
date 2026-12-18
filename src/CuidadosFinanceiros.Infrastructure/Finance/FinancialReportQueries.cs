using System.Data;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Infrastructure.Spaces;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Infrastructure.Finance;

public sealed class FinancialReportQueries(ApplicationDbContext database, SpaceAccess spaces, TimeProvider clock,
    CategoryCatalog categories, ReportFactsQueries facts, ReportPositionQueries positions, BudgetService budgets,
    ProjectionQueries projection)
{
    public const int MaximumDays = 1827;

    public async Task<FinancialReport?> ReadAsync(Guid actor, Guid spaceId, ReportFilter input, bool export, CancellationToken token)
    {
        var visible = await spaces.FindAsync(actor, spaceId, token);
        if (visible is null || !SpaceMembership.RoleAllows(visible.Role, export ? SpacePermission.Export : SpacePermission.Read))
            return null;
        var today = FinancialDates.LocalDate(clock.GetUtcNow(), visible.TimeZone);
        var currentMonth = ReportPositionQueries.FirstOfMonth(today);
        var endOfMonth = new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
        var from = input.From ?? currentMonth.AddMonths(-11);
        var through = input.To ?? endOfMonth;
        if (from > through || through.DayNumber - from.DayNumber + 1 > MaximumDays ||
            !Enum.IsDefined(input.Basis) || input.Status is { } status && !Enum.IsDefined(status) ||
            input.Kind is { } kind && !Enum.IsDefined(kind))
            throw new CatalogRuleException("Selecione datas em ordem, com até cinco anos, e filtros válidos.");
        var filter = input with { From = from, To = through };
        var cutoff = projection.MaterializedThrough(today, through);
        if (filter.Status is null or CashStatus.Pending)
            await projection.PrepareAsync(spaceId, cutoff, token);

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var space = await spaces.FindAsync(actor, spaceId, token);
        if (space is null || !SpaceMembership.RoleAllows(space.Role, export ? SpacePermission.Export : SpacePermission.Read))
            return null;
        var accounts = await database.FinancialAccounts.AsNoTracking().Where(a => a.SpaceId == spaceId).OrderBy(a => a.Name)
            .Select(a => new MovementAccount(a.Id, a.Name, a.ArchivedAt != null)).ToListAsync(token);
        var cards = await database.CreditCards.AsNoTracking().Where(c => c.SpaceId == spaceId).OrderBy(c => c.Name)
            .Select(c => new ReportCard(c.Id, c.Name)).ToListAsync(token);
        var labels = await categories.ListAsync(spaceId, token);
        if (filter.AccountId is { } account && accounts.All(a => a.Id != account) ||
            filter.CardId is { } card && cards.All(c => c.Id != card) ||
            filter.CategoryId is { } category && labels.All(c => c.Id != category))
            return null;
        var categoryIds = filter.CategoryId is { } chosen
            ? labels.Where(c => c.Id == chosen || c.ParentId == chosen).Select(c => c.Id).ToArray() : null;

        var (events, installments) = await facts.ReadAsync(spaceId, today, filter, categoryIds, labels, token);
        var assets = await positions.ReadAsync(spaceId, filter, today, space.TimeZone, token);
        var limits = filter.Basis == AccountingBasis.Competence && filter.AccountId == null && filter.CardId == null &&
            filter.Kind == null && filter.Status == null
            ? await budgets.ReportLimitsAsync(spaceId, filter.CategoryId, ReportPositionQueries.FirstOfMonth(from), through, token)
            : [];
        var processing = (filter.Status is null or CashStatus.Pending) && await projection.IsProcessingAsync(spaceId, cutoff, token);
        await transaction.CommitAsync(token);

        var options = new ReportOptions(accounts, cards, labels);
        var monthlyLookup = events.ToLookup(row => ReportPositionQueries.FirstOfMonth(row.Date));
        var annualLookup = events.ToLookup(row => row.Date.Year);
        var monthStarts = ReportPositionQueries.MonthStarts(from, through).ToArray();
        var limitLookup = limits.ToDictionary(l => l.Month, l => l.Amount);
        var months = monthStarts.Select(month => new ReportPeriod(month, ReportTotals.Of(monthlyLookup[month], filter.Basis),
            limitLookup.TryGetValue(month, out var limit) ? limit : null)).ToArray();
        var years = monthStarts.Select(month => month.Year).Distinct()
            .Select(year => new ReportPeriod(new(year, 1, 1), ReportTotals.Of(annualLookup[year], filter.Basis))).ToArray();
        return new(space, today, filter, options, ReportTotals.Of(events, filter.Basis), months, years,
            Breakdowns(options, events), assets, events, installments, processing);
    }

    private static ReportDimension[] Breakdowns(ReportOptions options, ReportFact[] facts)
    {
        var expenses = facts.Where(row => row.Direction == ReportDirection.Expense && row.Scenario != ReportScenario.Cancelled).ToArray();
        var categories = options.Categories.ToDictionary(c => c.Id);
        var accounts = options.Accounts.ToDictionary(a => a.Id, a => a.Name);
        var cards = options.Cards.ToDictionary(c => c.Id, c => c.Name);
        ReportDimension Split<TKey>(string label, Func<ReportFact, TKey> key, Func<TKey, string> name)
        {
            var groups = expenses.GroupBy(key).Select(bucket => new
            {
                bucket.Key,
                Detail = new ReportBreakdown(name(bucket.Key),
                    bucket.Where(row => row.Scenario == ReportScenario.Actual).Sum(row => row.Expense),
                    bucket.Where(row => row.Planned).Sum(row => row.Expense))
            }).ToArray();
            var repeatedLabels = groups.GroupBy(group => group.Detail.Label)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
            return new(label, groups.Select(group => repeatedLabels.Contains(group.Detail.Label) ? group.Detail with
                {
                    Label = group.Key is Guid id ? $"{group.Detail.Label} · {id.ToString("N")[..8]}" : $"{group.Detail.Label} · sem vínculo"
                } : group.Detail)
                .OrderByDescending(row => Math.Abs(row.Actual)).ThenByDescending(row => Math.Abs(row.Planned))
                .ThenBy(row => row.Label).ToArray());
        }

        return
        [
            Split("Categoria", row => row.CategoryId is { } id ? categories[id].ParentId ?? id : (Guid?)null,
                key => key is { } id ? categories[id].Name : "Sem categoria"),
            Split("Subcategoria", row => row.CategoryId is { } id && categories[id].ParentId.HasValue ? id : (Guid?)null,
                key => key is { } id ? $"{categories[categories[id].ParentId!.Value].Name} / {categories[id].Name}" : "Sem subcategoria"),
            Split("Conta", row => row.AccountId, key => key is { } id ? accounts[id] : "Sem conta indicada"),
            Split("Cartão", row => row.CardId, key => key is { } id ? cards[id] : "Despesas diretas"),
            Split("Periodicidade", row => row.Fixed, key => key switch { true => "Fixas", false => "Variáveis", _ => "Sem atribuição" }),
            Split("Essencialidade", row =>
            {
                if (row.CategoryId is not { } id) return (bool?)null;
                var category = categories[id];
                return category.IsEssential ?? (category.ParentId is { } parent ? categories[parent].IsEssential : null);
            }, key => key switch { true => "Essenciais", false => "Não essenciais", _ => "Sem classificação" })
        ];
    }
}
