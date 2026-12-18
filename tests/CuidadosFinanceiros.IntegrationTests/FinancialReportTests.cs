using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class FinancialReportTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgreSqlFact]
    public async Task BreakdownsKeepUserNamesSeparateFromBuiltInGroups()
    {
        var clock = new ReportClock(new DateOnly(2026, 1, 20));
        using var app = await NewAppAsync(clock);
        using var browser = app.NewBrowser();
        var user = await NewUserAsync(app, browser);
        var account = await AccountAsync(app, user, "Conta de pagamento", 100m);
        var category = await CategoryAsync(app, user, "Sem categoria", null, false);
        var card = await Write<CardEngine>(app, service => service.SaveCardAsync(user.Id, user.Space, null, Guid.NewGuid(),
            new CardProfile("Despesas diretas", CardBrand.Visa, 500m, 25, 7, account, FinanceColor.Green, null), default));
        await Write<CardEngine>(app, service => service.BuyAsync(user.Id, user.Space, card, Guid.NewGuid(),
            new PurchaseInput(category, "Compra", new DateOnly(2026, 1, 20), 60m, 1), default));
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == user.Space && i.CardId == card)
            .Select(i => i.Id).SingleAsync());
        clock.MoveTo(new DateOnly(2026, 2, 10));
        await Write<CardEngine>(app, service => service.PayAsync(user.Id, user.Space, card, invoice, Guid.NewGuid(),
            account, 60m, new DateOnly(2026, 2, 7), default));
        await RecordAsync(app, user, new(CashOperationKind.Expense, account, null, category,
            "Despesa direta", 40m, 0m, February, null, null), February);

        var report = await ReadAsync(app, user, FebruaryFilter with { Basis = AccountingBasis.Cash });
        Assert.Equal(100m, report.Totals.Expense);
        foreach (var dimension in report.Expenses.Where(d => d.Label is "Categoria" or "Cartão"))
        {
            Assert.Equal([60m, 40m], dimension.Rows.Select(row => row.Actual));
            Assert.Equal(2, dimension.Rows.Select(row => row.Label).Distinct().Count());
        }
    }

    private static readonly DateOnly January = new(2026, 1, 1);
    private static readonly DateOnly February = new(2026, 2, 1);
    private static readonly DateOnly FebruaryEnd = new(2026, 2, 28);
    private static readonly DateOnly Today = new(2026, 3, 15);
    private static readonly ReportFilter FebruaryFilter = new(February, FebruaryEnd);
    private const string UnsafeDescription = "=1+1;\"loja\"";
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [PostgreSqlFact]
    public async Task CompetenceAgreesWithDashboardWhileCashCountsSettlementOnce()
    {
        var clock = new ReportClock(January.AddDays(19));
        using var app = await NewAppAsync(clock);
        using var browser = app.NewBrowser();
        var user = await NewUserAsync(app, browser);
        var main = await AccountAsync(app, user, "Conta principal", 1000m);
        var wallet = await AccountAsync(app, user, "Carteira", 0m);
        var root = await CategoryAsync(app, user, "Despesas da casa", null, true);
        var child = await CategoryAsync(app, user, "Mercado", root, null);
        var card = await Write<CardEngine>(app, service => service.SaveCardAsync(user.Id, user.Space,
            null, Guid.NewGuid(), new CardProfile("Cartão A", CardBrand.Visa, 500m, 25, 7, main, FinanceColor.Green, null), default));
        var purchase = await Write<CardEngine>(app, service => service.BuyAsync(user.Id, user.Space, card, Guid.NewGuid(),
            new PurchaseInput(child, "Compra em duas parcelas", January.AddDays(19), 300m, 2), default));
        var first = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == user.Space && i.CardId == card)
            .OrderBy(i => i.DueDate).Select(i => i.Id).FirstAsync());
        clock.MoveTo(Today);
        await Write<CardEngine>(app, service => service.PayAsync(user.Id, user.Space, card, first, Guid.NewGuid(), main, 150m, February.AddDays(6), default));
        await RecordAsync(app, user, new(CashOperationKind.Income, main, null, user.Categories["Salário"], "Salário",
            500m, 0m, February.AddDays(4), null, null), January.AddDays(29));
        var expense = await RecordAsync(app, user, new(CashOperationKind.Expense, main, null, child, UnsafeDescription,
            35m, 0m, February.AddDays(8), February.AddDays(8), null), null);
        await Write<MovementEngine>(app, service => service.ConfirmAsync(user.Id, user.Space, expense, Guid.NewGuid(), 0, 20m, February.AddDays(8), default));
        await RecordAsync(app, user, new(CashOperationKind.Transfer, main, wallet, user.Categories["Transporte"], "Transferência interna",
            100m, 5m, February.AddDays(9), null, null), February.AddDays(9));
        await Write<RecurringEngine>(app, service => service.CreateAsync(user.Id, user.Space, Guid.NewGuid(),
            new(RecurrenceKind.Expense, false, "Internet fixa", 40m, child, main, null,
                new(February.AddDays(11), null, 1, RecurrenceFrequency.Monthly, null)), default));
        await Write<BudgetService>(app, service => service.SetLimitAsync(user.Id, user.Space, February, null, Guid.NewGuid(), 0, 250m, default));

        var competence = await ReadAsync(app, user, FebruaryFilter);
        var dashboard = await RunAsync<DashboardQueries, FinancialDashboard?>(app, service =>
            service.ReadAsync(user.Id, user.Space, February, default));
        Assert.Equal((dashboard!.Selected.Income, dashboard.Selected.Expense), (competence.Totals.Income, competence.Totals.Expense));
        Assert.Equal(new ReportTotals(500m, 175m, 0m, 75m, 0m), competence.Totals);
        Assert.Equal(.65m, competence.Totals.SavingsRate);
        Assert.Equal(.35m, competence.Totals.IncomeCommitment);
        Assert.Equal(250m, Assert.Single(competence.Months).Budget);
        Assert.Equal(competence.Totals, Assert.Single(competence.Years).Totals);
        Assert.Contains(new ReportBreakdown("Fixas", 0m, 40m), competence.Expenses.Single(x => x.Label == "Periodicidade").Rows);
        Assert.Contains(new ReportBreakdown("Essenciais", 170m, 75m), competence.Expenses.Single(x => x.Label == "Essencialidade").Rows);
        Assert.Equal(new ReportPosition(FebruaryEnd, 1325m, 150m), Assert.Single(competence.Positions));
        var installment = Assert.Single(competence.Installments);
        Assert.Equal((1, 2, 150m, January.AddDays(19), February.AddDays(6), true),
            (installment.Number, installment.Count, installment.Amount, installment.PurchaseDate, installment.Due, installment.Paid));

        var cash = await ReadAsync(app, user, FebruaryFilter with { Basis = AccountingBasis.Cash });
        Assert.Equal(new ReportTotals(0m, 175m, 0m, 225m, -175m), cash.Totals);
        Assert.Null(cash.Totals.SavingsRate);
        var settlement = Assert.Single(cash.Facts, f => f.Scenario == ReportScenario.Actual && f.CardId == card);
        Assert.Equal(CashOperationKind.InvoicePayment, settlement.Kind);
        Assert.Equal(-150m, settlement.Amount);
        Assert.DoesNotContain(competence.Facts, f => f.Kind == CashOperationKind.InvoicePayment);

        var filtered = await ReadAsync(app, user, FebruaryFilter with { CategoryId = root, Status = CashStatus.Realized,
            AccountId = main, CardId = card, Kind = CashOperationKind.Expense });
        Assert.Equal((0m, 150m, 0m), (filtered.Totals.Income, filtered.Totals.Expense, filtered.Totals.PlannedExpense));
        Assert.Equal(child, Assert.Single(filtered.Facts).CategoryId);
        var pending = await ReadAsync(app, user, FebruaryFilter with { CategoryId = child, Status = CashStatus.Pending });
        Assert.Equal(40m, Assert.Single(pending.Facts).Expense);
        Assert.Empty(pending.Installments);

        var range = await ReadAsync(app, user, new(new(2025, 12, 1), new(2026, 3, 31)));
        Assert.Equal([2025, 2026], range.Years.Select(p => p.Period.Year));
        Assert.Equal([1, 2], range.Installments.Select(s => s.Number));
        Assert.Equal(150m, range.Months.Single(p => p.Period.Month == 3).Totals.Expense);

        var payment = await app.WithDatabaseAsync(db => db.CardInvoicePayments.Where(p => p.SpaceId == user.Space && p.InvoiceId == first)
            .Select(p => p.OperationId).SingleAsync());
        await Write<CardEngine>(app, service => service.ReversePaymentAsync(user.Id, user.Space, card, first, Guid.NewGuid(),
            payment, February.AddDays(14), default));
        await Write<CardEngine>(app, service => service.RefundAsync(user.Id, user.Space, card, purchase, Guid.NewGuid(),
            30m, Today, "Estorno parcial da loja", default));
        var currentThrough = new DateOnly(2026, 4, 30);
        var reversed = await ReadAsync(app, user, new(February, currentThrough, AccountingBasis.Cash, CardId: card));
        Assert.Equal((0m, 0m), (reversed.Totals.Expense, reversed.Totals.CashFlow));
        Assert.Equal([-150m, 150m], reversed.Facts.Where(f => f.Scenario == ReportScenario.Actual)
            .OrderBy(f => f.Date).Select(f => f.Amount));
        var afterRefund = await ReadAsync(app, user, new(February, currentThrough, CardId: card));
        Assert.Equal(270m, afterRefund.Totals.Expense);
        Assert.Equal(270m, afterRefund.Positions[^1].CardDebt);
        Assert.Equal(1205m, afterRefund.Positions[^1].NetWorth);
        Assert.Contains(afterRefund.Facts, f => f.Kind == CashOperationKind.Reversal && f.Expense == -30m);
    }

    [PostgreSqlFact]
    public async Task PageAndDownloadsFilterDataAndProtectSpreadsheetCellsAndSpaceAccess()
    {
        using var app = await NewAppAsync();
        using var ownerBrowser = app.NewBrowser();
        using var readerBrowser = app.NewBrowser();
        using var guestBrowser = app.NewBrowser();
        var owner = await NewUserAsync(app, ownerBrowser);
        var reader = await NewUserAsync(app, readerBrowser);
        var family = await app.WithDatabaseAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var space = FinancialSpace.CreateFamily("Relatórios da família", now);
            db.FinancialSpaces.Add(space);
            db.Memberships.AddRange(SpaceMembership.Create(space, owner.Id, SpaceRole.Owner, now),
                SpaceMembership.Create(space, reader.Id, SpaceRole.Reader, now));
            await db.SaveChangesAsync();
            return space.Id;
        });
        var familyOwner = owner with { Space = family };
        var main = await AccountAsync(app, familyOwner, "Conta compartilhada", 100m);
        var category = await CategoryAsync(app, familyOwner, "Compras da família", null, false);
        await RecordAsync(app, familyOwner, new(CashOperationKind.Expense, main, null, category, UnsafeDescription,
            12.45m, 0m, February, null, null), February);
        await RecordAsync(app, familyOwner, new(CashOperationKind.Expense, main, null, category, "Fora do recorte",
            10_000_000_000_000.99m, 0m, January, null, null), January);
        const string query = "?de=2026-02-01&ate=2026-02-28&regime=1&situacao=2&tipo=4";
        var route = $"/espacos/{family}/relatorios";
        using var page = await readerBrowser.GetAsync(route + query);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await TestApplication.HtmlAsync(page);
        Assert.Contains("12,45", html);
        Assert.Contains("Comparativo anual", html);
        Assert.Contains("data-dashboard-chart", html);
        Assert.Contains($"formaction=\"{route}/csv\"", html);
        Assert.DoesNotContain("Fora do recorte", html);

        using var csv = await readerBrowser.GetAsync(route + "/csv" + query + $"&conta={main}");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        var bytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\"'=1+1;\"\"loja\"\"\"", text);
        Assert.Contains("\"-12,45\"", text);
        Assert.DoesNotContain("Fora do recorte", text);

        using var annual = await readerBrowser.GetAsync(route + "/csv" + query + "&aba=3");
        Assert.Equal(HttpStatusCode.OK, annual.StatusCode);
        Assert.Contains("\"2026\";\"0,00\";\"12,45\"", await annual.Content.ReadAsStringAsync());
        using var excel = await readerBrowser.GetAsync(route + "/excel" + query + $"&categoria={category}");
        Assert.Equal(HttpStatusCode.OK, excel.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.Content.Headers.ContentType?.MediaType);
        using var workbook = new ZipArchive(new MemoryStream(await excel.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
        Assert.Equal(7, workbook.Entries.Count(entry => entry.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)));
        using var entries = workbook.GetEntry("xl/worksheets/sheet2.xml")!.Open();
        var xml = XDocument.Load(entries);
        Assert.Empty(xml.Descendants(Sheet + "f"));
        Assert.Contains(xml.Descendants(Sheet + "c"), cell =>
            (string?)cell.Attribute("t") == "inlineStr" && cell.Value == UnsafeDescription);
        Assert.Contains(xml.Descendants(Sheet + "c"), cell =>
            (string?)cell.Attribute("s") == "2" && (string?)cell.Element(Sheet + "v") == "-12.45");
        Assert.DoesNotContain("Fora do recorte", xml.ToString());

        using var large = await readerBrowser.GetAsync(route + "/excel?de=2026-01-01&ate=2026-01-01&tipo=4");
        Assert.Equal(HttpStatusCode.OK, large.StatusCode);
        using var largeWorkbook = new ZipArchive(new MemoryStream(await large.Content.ReadAsByteArrayAsync()), ZipArchiveMode.Read);
        using var largeEntries = largeWorkbook.GetEntry("xl/worksheets/sheet2.xml")!.Open();
        Assert.Contains(XDocument.Load(largeEntries).Descendants(Sheet + "c"), cell =>
            (string?)cell.Attribute("t") == "inlineStr" && cell.Value.Contains("10.000.000.000.000,99", StringComparison.Ordinal));

        using var crossSpace = await readerBrowser.GetAsync(route + "/excel" + query + $"&categoria={reader.Categories["Alimentação"]}");
        Assert.Equal(HttpStatusCode.NotFound, crossSpace.StatusCode);
        using var invalid = await readerBrowser.GetAsync(route + "/csv?conta=invalida");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var unauthenticated = await guestBrowser.GetAsync(route + "/csv" + query);
        Assert.Equal(HttpStatusCode.Redirect, unauthenticated.StatusCode);
        await app.WithDatabaseAsync(async db =>
        {
            var member = await db.Memberships.SingleAsync(m => m.UserId == reader.Id && m.SpaceId == family);
            member.Revoke(DateTimeOffset.UtcNow);
            return await db.SaveChangesAsync();
        });
        using var revoked = await readerBrowser.GetAsync(route + "/excel" + query);
        Assert.Equal(HttpStatusCode.NotFound, revoked.StatusCode);
    }

    private async Task<TestApplication> NewAppAsync(ReportClock? clock = null)
    {
        var app = new TestApplication(database.ConnectionString, clock: clock ?? new ReportClock(Today));
        try
        {
            await app.WithDatabaseAsync(async db => { await db.Database.MigrateAsync(); return true; });
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    private static async Task<User> NewUserAsync(TestApplication app, HttpClient browser)
    {
        var address = TestApplication.NewAddress();
        var id = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == id)
            .Select(s => s.Id).SingleAsync());
        var categories = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space)
            .ToDictionaryAsync(c => c.Name, c => c.Id));
        return new(id, space, categories);
    }

    private static Task<Guid> AccountAsync(TestApplication app, User user, string name, decimal balance) =>
        Write<AccountCatalog>(app, service => service.CreateAsync(user.Id, user.Space,
            new AccountProfile(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            balance, January, Guid.NewGuid(), default));

    private static Task<Guid> CategoryAsync(TestApplication app, User user, string name, Guid? parent, bool? essential) =>
        Write<CategoryCatalog>(app, service => service.SaveAsync(user.Id, user.Space, null,
            new CategoryProfile(name, CategoryKind.Expense, parent, FinanceColor.Green, FinanceIcon.Basket, essential), default));

    private static Task<Guid> RecordAsync(TestApplication app, User user, CashEntry entry, DateOnly? effective) =>
        Write<MovementEngine>(app, service => service.CreateAsync(user.Id, user.Space, Guid.NewGuid(), entry,
            effective.HasValue ? CashStatus.Realized : CashStatus.Pending, effective, false, default));

    private static async Task<FinancialReport> ReadAsync(TestApplication app, User user, ReportFilter filter) =>
        (await RunAsync<FinancialReportQueries, FinancialReport?>(app, service =>
            service.ReadAsync(user.Id, user.Space, filter, export: false, default)))!;

    private static async Task<Guid> Write<TService>(TestApplication app, Func<TService, Task<CatalogResult>> action) where TService : notnull
    {
        var result = await RunAsync(app, action);
        Assert.True(result.Outcome == CatalogOutcome.Success, result.Error ?? result.Outcome.ToString());
        return result.ResourceId!.Value;
    }

    private static async Task<TResult> RunAsync<TService, TResult>(TestApplication app, Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private sealed record User(Guid Id, Guid Space, Dictionary<string, Guid> Categories);
    private sealed class ReportClock(DateOnly start) : TimeProvider
    {
        private long ticks = AtNoon(start);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void MoveTo(DateOnly date) => Interlocked.Exchange(ref ticks, AtNoon(date));
        private static long AtNoon(DateOnly date) => date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
    }
}
