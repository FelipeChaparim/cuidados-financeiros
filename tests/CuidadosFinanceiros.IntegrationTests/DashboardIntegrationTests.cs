using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class DashboardIntegrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly January20 = new(2026, 1, 20);
    private static readonly DateOnly February = new(2026, 2, 1);
    private static readonly DateOnly March10 = new(2026, 3, 10);

    [PostgreSqlFact]
    public async Task DashboardReconcilesCompetenceCashInvoicesAndForecast()
    {
        var clock = new DashboardClock(January20);
        using var app = await NewAppAsync(clock);
        using var browser = app.NewBrowser();
        var setup = await CreateSpaceAsync(app, browser);
        var main = await AccountAsync(app, setup, "Conta da casa", 1000m);
        var second = await AccountAsync(app, setup, "Carteira da casa", 200m);
        var child = Success(await RunAsync<CategoryCatalog, CatalogResult>(app, service => service.SaveAsync(setup.Actor, setup.Space,
            null, new CategoryProfile("Mercado do bairro", CategoryKind.Expense, setup.Categories["Alimentação"],
                FinanceColor.Green, FinanceIcon.Basket, null), default)));
        var card = Success(await RunAsync<CardEngine, CatalogResult>(app, service => service.SaveCardAsync(setup.Actor, setup.Space,
            null, Guid.NewGuid(), new CardProfile("Cartão principal", CardBrand.Visa, 500m, 25, 7, main, FinanceColor.Green, null), default)));
        var purchase = Success(await RunAsync<CardEngine, CatalogResult>(app, service => service.BuyAsync(setup.Actor, setup.Space,
            card, Guid.NewGuid(), new PurchaseInput(child, "Compra parcelada", January20, 300m, 2), default)));
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == setup.Space)
            .OrderBy(i => i.DueDate).Select(i => i.Id).FirstAsync());

        clock.MoveTo(new(2026, 2, 12));
        Success(await RunAsync<CardEngine, CatalogResult>(app, service => service.PayAsync(setup.Actor, setup.Space, card, invoice,
            Guid.NewGuid(), main, 150m, new(2026, 2, 7), default)));
        Success(await RunAsync<CardEngine, CatalogResult>(app, service => service.RefundAsync(setup.Actor, setup.Space, card, purchase,
            Guid.NewGuid(), 30m, new(2026, 2, 10), "Devolução da loja", default)));
        await RecordAsync(app, setup, new(CashOperationKind.Income, main, null, setup.Categories["Salário"],
            "Salário registrado", 500m, 0m, new(2026, 2, 5), null, null), new(2026, 1, 30));
        var food = await RecordAsync(app, setup, new(CashOperationKind.Expense, main, null, child, "Mercado mensal",
            80m, 0m, new(2026, 2, 9), null, null), new(2026, 2, 9));
        Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.ReverseAsync(setup.Actor, setup.Space,
            food, Guid.NewGuid(), 20m, new(2026, 2, 12), "Reembolso parcial", default)));
        var transferDay = new DateOnly(2026, 2, 10);
        await RecordAsync(app, setup, new(CashOperationKind.Transfer, main, second, setup.Categories["Transporte"],
            "Transferência entre contas", 100m, 5m, transferDay, null, null), transferDay);
        Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.AdjustAccountAsync(setup.Actor, setup.Space,
            main, 40m, "Conferência de saldo", new(2026, 2, 11), Guid.NewGuid(), default)));

        clock.MoveTo(March10);
        async Task Forecast(CashOperationKind kind, string description, decimal amount, DateOnly due, Guid category,
            Guid? destination = null, decimal fee = 0) => await RecordAsync(app, setup,
                new(kind, main, destination, category, description, amount, fee, due, due, null), null);
        await Forecast(CashOperationKind.Expense, "Internet vencida", 30m, new(2026, 3, 8), child);
        await Forecast(CashOperationKind.Expense, "Internet a vencer", 45m, new(2026, 3, 11), child);
        await Forecast(CashOperationKind.Expense, "Compromisso de novembro", 22m, new(2026, 11, 10), child);
        await Forecast(CashOperationKind.Income, "Receita prevista", 60m, new(2026, 3, 12), setup.Categories["Salário"]);
        await Forecast(CashOperationKind.Transfer, "Transferência prevista", 80m, new(2026, 3, 15),
            setup.Categories["Transporte"], second, 4m);
        Success(await RunAsync<RecurringEngine, CatalogResult>(app, service => service.CreateAsync(setup.Actor, setup.Space,
            Guid.NewGuid(), new(RecurrenceKind.Card, true, "Assinatura mensal", 25m, child, null, card,
                new(new(2026, 3, 17), null, 1, RecurrenceFrequency.Monthly, null)), default)));

        var dash = await ReadAsync(app, setup, February);
        Assert.Equal(1525m, dash.Projection.RealizedBalance);
        Assert.Equal(1361m, dash.Projection.Days[^1].Balance);
        Assert.Equal(1700m, dash.CashTrend[0].Balance);
        Assert.Equal(1525m, dash.CashTrend[^1].Balance);
        Assert.Equal(500m, dash.Selected.Income);
        Assert.Equal(215m, dash.Selected.Expense);
        Assert.Equal(285m, dash.Selected.Net);
        Assert.Equal(.57m, dash.Selected.SavingsRate);
        Assert.Equal([new CategoryExpense("Alimentação", 210m), new CategoryExpense("Transporte", 5m)], dash.Expenses);
        Assert.Equal(new PayableCounts(4, 1), dash.Payables);
        Assert.Equal(1, dash.OpenInvoices);
        Assert.Equal(120m, dash.OpenInvoiceAmount);
        Assert.Equal(380m, dash.RemainingLimits);
        Assert.Equal(224m, dash.Committed);
        Assert.Equal(new MonthlyPayables(new(2026, 3, 1), 79m, 120m), dash.FuturePayables[0]);
        Assert.Equal(new MonthlyPayables(new(2026, 4, 1), 0m, 25m), dash.FuturePayables[1]);
        Assert.Equal([45m, 4m, 25m], dash.Upcoming.Select(entry => entry.Payable));
        Assert.Contains(dash.Recent, item => item.Kind == CashOperationKind.InvoicePayment && item.CashImpact == -150m);
        Assert.Contains(dash.Recent, item => item.Kind == CashOperationKind.Transfer && item.CashImpact == -5m);

        using var refreshedSession = await TestApplication.LoginAsync(browser, setup.Email);
        Assert.Equal(HttpStatusCode.Redirect, refreshedSession.StatusCode);
        using var page = await browser.GetAsync($"/espacos/{setup.Space}?periodo=2026-02");
        var html = await TestApplication.HtmlAsync(page);
        Assert.Contains("fevereiro de 2026", html);
        Assert.Contains("1.361,00", html);
        Assert.Contains("Mercado mensal", html);
        Assert.Contains("Internet a vencer", html);
        Assert.Equal(5, html.Split("data-dashboard-chart").Length - 1);
        Assert.DoesNotContain("Dados fictícios", html);
        Assert.Contains($"/espacos/{setup.Space}/movimentacoes/nova?tipo=3", html);
        using var shortcut = await browser.GetAsync($"/espacos/{setup.Space}/movimentacoes/nova?tipo=3");
        Assert.Matches("""<option\b(?=[^>]*\bselected\b)(?=[^>]*\bvalue="3")[^>]*>Receita</option>""",
            await TestApplication.HtmlAsync(shortcut));
    }

    [PostgreSqlFact]
    public async Task CorrectionsAndRefundReversalsRetainTheirOwnCompetence()
    {
        using var app = await NewAppAsync(new DashboardClock(March10));
        using var browser = app.NewBrowser();
        var setup = await CreateSpaceAsync(app, browser);
        var account = await AccountAsync(app, setup, "Conta corrente", 200m);
        var income = await RecordAsync(app, setup, new(CashOperationKind.Income, account, null, setup.Categories["Salário"],
            "Receita original", 100m, 0m, January20, null, null), January20);
        var refund = Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.ReverseAsync(setup.Actor,
            setup.Space, income, Guid.NewGuid(), 40m, February, "Devolução registrada", default)));
        Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.ReverseAsync(setup.Actor,
            setup.Space, refund, Guid.NewGuid(), 40m, March10, "Devolução corrigida", default)));

        var partial = new CashEntry(CashOperationKind.Expense, account, null, setup.Categories["Saúde"],
            "Despesa corrigida", 15m, 0m, February, null, null);
        var expense = await RecordAsync(app, setup, partial, February);
        Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.EditAsync(setup.Actor, setup.Space,
            expense, Guid.NewGuid(), 0, partial with { Amount = 25m }, February, default)));

        var feb = await ReadAsync(app, setup, February);
        Assert.Equal(-40m, feb.Selected.Income);
        Assert.Equal(25m, feb.Selected.Expense);
        Assert.Equal(-65m, feb.Selected.Net);
        Assert.Null(feb.Selected.SavingsRate);
        var current = await ReadAsync(app, setup, null);
        Assert.Equal(40m, current.Selected.Income);
        Assert.Equal(0m, current.Selected.Expense);
        Assert.Equal(1m, current.Selected.SavingsRate);
        Assert.Equal(feb.Projection.RealizedBalance, current.Projection.RealizedBalance);
        Assert.Equal(275m, current.CashTrend[^1].Balance);
    }

    [PostgreSqlFact]
    public async Task ANewSpaceHasRealEmptyStatesAndIsIsolated()
    {
        using var app = await NewAppAsync(new DashboardClock(March10));
        using var browser = app.NewBrowser();
        using var outsider = app.NewBrowser();
        var setup = await CreateSpaceAsync(app, browser);
        var other = await CreateSpaceAsync(app, outsider);
        await AccountAsync(app, other, "Conta particular de terceiro", 500m);
        var data = await ReadAsync(app, setup, null);
        Assert.Equal(0m, data.Projection.RealizedBalance);
        Assert.Equal(0m, data.Projection.Days[^1].Balance);
        Assert.Null(data.Selected.SavingsRate);
        Assert.Empty(data.Accounts);
        Assert.Empty(data.Cards);

        using var own = await browser.GetAsync($"/espacos/{setup.Space}");
        var html = await TestApplication.HtmlAsync(own);
        Assert.Contains("Nenhum cartão cadastrado", html);
        Assert.Contains("Nenhuma conta ativa cadastrada", html);
        Assert.DoesNotContain("Conta particular de terceiro", html);
        using var foreign = await outsider.GetAsync($"/espacos/{setup.Space}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var invalid = await browser.GetAsync($"/espacos/{setup.Space}?periodo=2026-99");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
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

    private static async Task<Setup> CreateSpaceAsync(TestApplication app, HttpClient browser)
    {
        var email = TestApplication.NewAddress();
        var user = await app.ActivateAsync(browser, email);
        using var login = await TestApplication.LoginAsync(browser, email);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == user).Select(s => s.Id).SingleAsync());
        var categories = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space).ToDictionaryAsync(c => c.Name, c => c.Id));
        return new(user, space, email, categories);
    }

    private static async Task<Guid> AccountAsync(TestApplication app, Setup setup, string name, decimal balance) =>
        Success(await RunAsync<AccountCatalog, CatalogResult>(app, service => service.CreateAsync(setup.Actor, setup.Space,
            new AccountProfile(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            balance, new(2026, 1, 1), Guid.NewGuid(), default)));

    private static async Task<Guid> RecordAsync(TestApplication app, Setup setup, CashEntry entry, DateOnly? effective) =>
        Success(await RunAsync<MovementEngine, CatalogResult>(app, service => service.CreateAsync(setup.Actor, setup.Space,
            Guid.NewGuid(), entry, effective.HasValue ? CashStatus.Realized : CashStatus.Pending, effective, false, default)));

    private static async Task<FinancialDashboard> ReadAsync(TestApplication app, Setup setup, DateOnly? period) =>
        (await RunAsync<DashboardQueries, FinancialDashboard?>(app, service => service.ReadAsync(setup.Actor, setup.Space, period, default)))!;

    private static Guid Success(CatalogResult result)
    {
        Assert.True(result.Outcome == CatalogOutcome.Success, result.Error ?? result.Outcome.ToString());
        return result.ResourceId!.Value;
    }

    private static async Task<TResult> RunAsync<TService, TResult>(TestApplication app, Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private sealed record Setup(Guid Actor, Guid Space, string Email, Dictionary<string, Guid> Categories);
    private sealed class DashboardClock(DateOnly start) : TimeProvider
    {
        private long ticks = start.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void MoveTo(DateOnly date) => Interlocked.Exchange(ref ticks, date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks);
    }
}
