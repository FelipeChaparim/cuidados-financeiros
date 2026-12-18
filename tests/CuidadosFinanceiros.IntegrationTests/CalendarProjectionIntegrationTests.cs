using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class CalendarProjectionIntegrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly January20 = new(2026, 1, 20);
    private static readonly DateOnly February10 = new(2026, 2, 10);

    [PostgreSqlFact]
    public async Task CalendarShowsOriginalDatesAndProjectionUpdatesAfterConfirmingReceiptsAndInvoices()
    {
        var clock = new TestClock(January20);
        using var app = await NewAppAsync(clock);
        using var browser = app.NewBrowser();
        var s = await SetupAsync(app, browser);
        var second = await AccountAsync(app, s.Actor, s.Space, "Outra conta", 25m);
        var child = Success(await Run<CategoryCatalog, CatalogResult>(app, catalog => catalog.SaveAsync(s.Actor, s.Space,
            null, new("Feira", CategoryKind.Expense, s.Expense, FinanceColor.Green, FinanceIcon.Basket, null), default)));
        var card = await CardAsync(app, s, s.Account);
        Success(await Run<CardEngine, CatalogResult>(app, service => service.BuyAsync(s.Actor, s.Space, card, Guid.NewGuid(),
            new(child, "Compra em três parcelas", January20, 60m, 3), default)));
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == s.Space)
            .OrderBy(i => i.DueDate).Select(i => i.Id).FirstAsync());
        var lateDate = new DateOnly(2026, 1, 31);
        await EntryAsync(app, s, new(CashOperationKind.Expense, s.Account, null, child, "Feira vencida", 140m, 0m,
            lateDate, lateDate, null));
        var incomeDate = February10.AddDays(5);
        var income = await EntryAsync(app, s, new(CashOperationKind.Income, s.Account, null, s.Income, "Aluguel a receber", 100m, 0m,
            incomeDate, incomeDate, null));
        var transferDate = February10.AddDays(6);
        await EntryAsync(app, s, new(CashOperationKind.Transfer, s.Account, second, s.Expense, "Transferência prevista", 30m, 2m,
            transferDate, transferDate, null));
        clock.MoveTo(February10);
        using var login = await TestApplication.LoginAsync(browser, s.Email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var january = await CalendarAsync(app, s, lateDate);
        Assert.Equal(lateDate, Assert.Single(january.Events).Entry.Date);
        Assert.Equal(new DateOnly(2026, 2, 7), Assert.Single(january.Overdue, e => e.Entry.Invoice).Entry.Date);
        var february = await CalendarAsync(app, s, February10);
        var bill = Assert.Single(february.Events, e => e.Entry.Invoice);
        Assert.Equal(20m, bill.Entry.Statement!.Installments);
        Assert.True(bill.Entry.Statement.CanPay);
        Assert.Contains(child, bill.Entry.Statement.CategoryIds);
        Assert.Single(february.Events, e => e.Entry.Cash?.Kind == CashOperationKind.Transfer);
        var filtered = await CalendarAsync(app, s, February10, s.Account, s.Expense);
        Assert.DoesNotContain(filtered.Events, e => e.Entry.OperationId == income);
        Assert.Equal(-20m, Assert.Single(filtered.Events, e => e.Entry.Invoice).Entry.Amount);
        Assert.Empty((await CalendarAsync(app, s, February10, second, s.Expense)).Overdue);

        var projected = await ProjectionAsync(app, s, 3);
        Assert.Equal(125m, projected.RealizedBalance);
        Assert.Equal(-35m, projected.Days[0].Balance);
        Assert.Equal(23m, projected.Days[^1].Balance);
        Assert.Equal(new DeficitPeriod(February10, incomeDate.AddDays(-1), -35m), Assert.Single(ProjectionSummary.Deficits(projected.Days)));
        var summary = ProjectionSummary.ByMonth(projected)[0];
        Assert.Equal(100m, summary.Income);
        Assert.Equal(2m, summary.Payables);
        Assert.Equal(.02m, summary.IncomeCommitment);

        var agenda = $"/espacos/{s.Space}/calendario";
        using var alias = await browser.GetAsync($"/espacos/{s.Space}/interface/calendario");
        Assert.Equal(agenda, alias.Headers.Location!.OriginalString);
        using var calendarGrid = await browser.GetAsync(agenda + "?periodo=2026-02");
        Assert.Contains("calendário", (await TestApplication.HtmlAsync(calendarGrid)).ToLowerInvariant());
        using var calendarList = await browser.GetAsync(agenda + "?periodo=2026-02&visao=lista");
        var list = await TestApplication.HtmlAsync(calendarList);
        var invoiceAction = $"/espacos/{s.Space}/cartoes/{card}/faturas/{invoice}/acao/pagar";
        var incomeAction = $"/espacos/{s.Space}/movimentacoes/{income}/acao/confirmar";
        Assert.Contains(invoiceAction, list);
        Assert.Contains(incomeAction, list);
        using var paid = await TestApplication.SubmitAsync(browser, invoiceAction, ("Form.AccountId", s.Account.ToString()),
            ("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Amount", "20,00"), ("Form.Date", "2026-02-10"));
        Assert.Equal(HttpStatusCode.Redirect, paid.StatusCode);
        using var received = await TestApplication.SubmitAsync(browser, incomeAction, ("Form.Version", "0"),
            ("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Amount", "90,00"), ("Form.Date", "2026-02-10"));
        Assert.Equal(HttpStatusCode.Redirect, received.StatusCode);

        var revised = await ProjectionAsync(app, s, 3);
        Assert.Equal(195m, revised.RealizedBalance);
        Assert.Equal(55m, revised.Days[0].Balance);
        Assert.Empty(ProjectionSummary.Deficits(revised.Days));
        Assert.DoesNotContain(revised.Days.SelectMany(day => day.Entries), entry =>
            entry.OperationId == income || entry.InvoiceId == invoice);
        Assert.Contains((await CalendarAsync(app, s, February10)).Events, e => e.Realized && e.Entry.Date == February10 &&
            e.Entry.OperationId == income);
    }

    [PostgreSqlFact]
    public async Task ExtendedHorizonsEstimateRecurringCashAndCardsWithoutCreatingOccurrences()
    {
        var clock = new TestClock(January20);
        using var app = await NewAppAsync(clock);
        using var browser = app.NewBrowser();
        var s = await SetupAsync(app, browser);
        var income = Guid.NewGuid();
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, income,
            new(RecurrenceKind.Income, false, "Receita mensal", 10m, s.Income, s.Account, null,
                new(new(2026, 1, 31), null, 12, RecurrenceFrequency.Monthly, null)), default)));
        var june = new DateOnly(2026, 6, 5);
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            new(RecurrenceKind.Expense, true, "Seguro anual", 15m, s.Expense, s.Account, null,
                new(june, null, 1, RecurrenceFrequency.Annual, null)), default)));
        var card = await CardAsync(app, s, null);
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            new(RecurrenceKind.Card, true, "Assinatura no cartão", 25m, s.Expense, null, card,
                new(new(2026, 9, 27), null, 1, RecurrenceFrequency.Annual, null)), default)));
        var december = new DateOnly(2026, 12, 28);
        await EntryAsync(app, s, new(CashOperationKind.Expense, s.Account, null, s.Expense, "Licença de dezembro", 4m,
            0m, december, december, null));

        var shortTerm = await ProjectionAsync(app, s, 3);
        var average = await ProjectionAsync(app, s, 6);
        var year = await ProjectionAsync(app, s, 12);
        Assert.Equal(new DateOnly(2026, 4, 20), shortTerm.Through);
        Assert.Equal(130m, shortTerm.Days[^1].Balance);
        Assert.Equal(145m, average.Days[^1].Balance);
        Assert.Equal(176m, year.Days[^1].Balance);
        Assert.False(year.ProcessingPending);
        Assert.Equal(3, await app.WithDatabaseAsync(db => db.RecurrenceOccurrences.CountAsync(o => o.SpaceId == s.Space)));
        Assert.Equal(new DateOnly(2026, 11, 7), Assert.Single(year.Unassigned).Date);
        var virtualCharge = Assert.Single(Assert.Single(year.Unassigned).Statement!.RecurringCharges);
        Assert.True(virtualCharge.Simulated);
        Assert.Equal("Assinatura no cartão", virtualCharge.Description);
        var byAccount = await ProjectionAsync(app, s, 12, [s.Account]);
        Assert.Equal(201m, byAccount.Days[^1].Balance);
        Assert.Equal(25m, Assert.Single(byAccount.Unassigned).Payable);
        var calendar = await CalendarAsync(app, s, new(2026, 6, 1), null, s.Expense);
        Assert.True(Assert.Single(calendar.Events).Entry.Cash!.Simulated);
        Assert.Equal(june, Assert.Single(calendar.Events).Entry.Date);

        using var projected = await browser.GetAsync($"/espacos/{s.Space}/projecao?meses=12&visao=mensal");
        var html = await TestApplication.HtmlAsync(projected);
        Assert.Contains("Detalhamento mensal", html);
        Assert.Contains("Comprometimento da renda", html);
        Assert.Contains("Seguro anual", html);
        Assert.Contains("Assinatura no cartão", html);
        using var invalid = await browser.GetAsync($"/espacos/{s.Space}/projecao?meses=24");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var denied = await browser.GetAsync($"/espacos/{s.Space}/calendario?conta={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        clock.MoveTo(new(2026, 4, 25));
        var advanced = await ProjectionAsync(app, s, 6);
        var april = new DateOnly(2026, 4, 30);
        Assert.False(Assert.Single(advanced.Days.Single(d => d.Date == april).Entries).Cash!.Simulated);
        Assert.Equal(7, await app.WithDatabaseAsync(db => db.RecurrenceOccurrences.CountAsync(o => o.SpaceId == s.Space)));
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.ChangeStateAsync(s.Actor, s.Space, income,
            0, RecurrenceState.Cancelled, default)));
        var cancelled = await ProjectionAsync(app, s, 12);
        Assert.DoesNotContain(cancelled.Days.SelectMany(d => d.Entries), e => e.Date >= april && e.Cash?.SeriesId == income);
    }

    private async Task<TestApplication> NewAppAsync(TimeProvider clock)
    {
        var app = new TestApplication(database.ConnectionString, clock: clock);
        try
        {
            await app.WithDatabaseAsync(async db => { await db.Database.MigrateAsync(); return true; });
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    private static async Task<Setup> SetupAsync(TestApplication app, HttpClient browser)
    {
        var email = TestApplication.NewAddress();
        var actor = await app.ActivateAsync(browser, email);
        using var login = await TestApplication.LoginAsync(browser, email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == actor)
            .Select(s => s.Id).SingleAsync());
        var account = await AccountAsync(app, actor, space, "Conta principal", 100m);
        var categories = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space)
            .ToDictionaryAsync(c => c.Name, c => c.Id));
        return new(actor, space, account, categories["Alimentação"], categories["Salário"], email);
    }

    private static async Task<Guid> AccountAsync(TestApplication app, Guid actor, Guid space, string name, decimal opening) =>
        Success(await Run<AccountCatalog, CatalogResult>(app, service => service.CreateAsync(actor, space,
            new(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet), opening,
            January20.AddDays(-1), Guid.NewGuid(), default)));

    private static async Task<Guid> CardAsync(TestApplication app, Setup s, Guid? account) =>
        Success(await Run<CardEngine, CatalogResult>(app, service => service.SaveCardAsync(s.Actor, s.Space, null,
            Guid.NewGuid(), new("Cartão agenda", CardBrand.Visa, 500m, 25, 7, account, FinanceColor.Green, null), default)));

    private static async Task<Guid> EntryAsync(TestApplication app, Setup s, CashEntry entry) =>
        Success(await Run<MovementEngine, CatalogResult>(app, service => service.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            entry, CashStatus.Pending, null, false, default)));

    private static async Task<FinancialCalendar> CalendarAsync(TestApplication app, Setup s, DateOnly month,
        Guid? account = null, Guid? category = null) =>
        (await Run<CalendarQueries, FinancialCalendar?>(app, query => query.ReadAsync(s.Actor, s.Space, month, account, category, default)))!;

    private static async Task<BalanceProjection> ProjectionAsync(TestApplication app, Setup s, int months, Guid[]? accounts = null) =>
        (await Run<ProjectionQueries, BalanceProjection?>(app, query => query.CalculateAsync(s.Actor, s.Space, accounts ?? [], default, months)))!;

    private static async Task<TResult> Run<TService, TResult>(TestApplication app, Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private static Guid Success(CatalogResult result)
    {
        Assert.True(result.Outcome == CatalogOutcome.Success, result.Error ?? result.Outcome.ToString());
        return result.ResourceId!.Value;
    }

    private sealed record Setup(Guid Actor, Guid Space, Guid Account, Guid Expense, Guid Income, string Email);
    private sealed class TestClock(DateOnly date) : TimeProvider
    {
        private long ticks = date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void MoveTo(DateOnly next) => Interlocked.Exchange(ref ticks, next.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks);
    }
}
