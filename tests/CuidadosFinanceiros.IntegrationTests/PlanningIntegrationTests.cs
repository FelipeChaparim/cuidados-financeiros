using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class PlanningIntegrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly January20 = new(2026, 1, 20);
    private static readonly DateOnly February = new(2026, 2, 1);
    private static readonly DateOnly March = new(2026, 3, 1);

    [PostgreSqlFact]
    public async Task BudgetsCombineNetActualAndForecastWithoutDuplicatingChildCategoriesOrInvoicePayments()
    {
        var clock = new PlanningClock(January20);
        using var app = await NewAppAsync(clock);
        var s = await SetupAsync(app);
        var root = s.Categories["Alimentação"];
        var child = Success(await Run<CategoryCatalog, CatalogResult>(app, c => c.SaveAsync(s.Actor, s.Space, null,
            new CategoryProfile("Feira", CategoryKind.Expense, root, FinanceColor.Green, FinanceIcon.Basket, null), default)));
        var card = Success(await Run<CardEngine, CatalogResult>(app, engine => engine.SaveCardAsync(s.Actor, s.Space, null, Guid.NewGuid(),
            new("Cartão", CardBrand.Visa, 1000m, 25, 7, s.Account, FinanceColor.Green, null), default)));
        Success(await Run<CardEngine, CatalogResult>(app, engine => engine.BuyAsync(s.Actor, s.Space, card, Guid.NewGuid(),
            new(child, "Compra parcelada", January20, 60m, 2), default)));
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == s.Space)
            .OrderBy(i => i.DueDate).Select(i => i.Id).FirstAsync());
        clock.MoveTo(February.AddDays(9));
        Success(await Run<CardEngine, CatalogResult>(app, engine => engine.PayAsync(s.Actor, s.Space, card, invoice,
            Guid.NewGuid(), s.Account, 30m, February.AddDays(6), default)));
        var second = await NewAccount(app, s.Actor, s.Space, "Conta de destino", 0m);
        Success(await RecordAsync(app, s, s.Account, child, 87m, February.AddDays(4), true));
        Success(await Run<MovementEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            new(CashOperationKind.Transfer, s.Account, second, s.Categories["Transporte"], "Transferência", 50m, 3m, February, null, null),
            CashStatus.Realized, February, false, default)));
        Success(await RecordAsync(app, s, s.Account, root, 35m, February.AddDays(15), false));
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            new(RecurrenceKind.Expense, false, "Feira recorrente", 45m, child, s.Account, null,
                new(February.AddDays(13), null, 1, RecurrenceFrequency.Monthly, null)), default)));
        Success(await Run<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, Guid.NewGuid(),
            new(RecurrenceKind.Card, true, "Assinatura no cartão", 18m, child, null, card,
                new(February.AddDays(13), null, 1, RecurrenceFrequency.Monthly, null)), default)));

        await Limit(app, s, February, null, 500m);
        await Limit(app, s, February, root, 400m);
        await Limit(app, s, February, child, 100m);
        var feb = await ReadBudget(app, s, February);
        var general = Assert.Single(feb.Items, i => i.General).Usage;
        Assert.Equal(new BudgetUsage(500m, 120m, 80m), general);
        Assert.Equal(380m, general.Remaining);
        Assert.Equal(300m, general.ProjectedRemaining);
        Assert.Equal(new BudgetUsage(400m, 117m, 80m), Assert.Single(feb.Items, i => i.CategoryId == root).Usage);
        Assert.Equal(new BudgetUsage(100m, 117m, 45m), Assert.Single(feb.Items, i => i.CategoryId == child).Usage);
        var dash = await Run<DashboardQueries, FinancialDashboard?>(app, query => query.ReadAsync(s.Actor, s.Space, February, default));
        Assert.Equal(general.Realized, dash!.Selected.Expense);
        Assert.Equal(general, Assert.Single(dash.Budgets, b => b.General).Usage);

        await Limit(app, s, March, null, 410m);
        var copyKey = Guid.NewGuid();
        for (var i = 0; i < 2; i++)
            Assert.Equal(CatalogOutcome.Success, (await Run<BudgetService, CatalogResult>(app, service =>
                service.ReplicateAsync(s.Actor, s.Space, March, copyKey, default))).Outcome);
        var march = await ReadBudget(app, s, March);
        Assert.Equal(3, march.Items.Count);
        Assert.Equal(3, march.Revisions.Count);
        Assert.Equal([March, February], march.History);
        Assert.Equal(new BudgetUsage(410m, 30m, 18m), Assert.Single(march.Items, i => i.General).Usage);
        Assert.Equal(500m, Assert.Single((await ReadBudget(app, s, February)).Items, i => i.General).Usage.Limit);
    }

    [PostgreSqlFact]
    public async Task GoalWithdrawalsAndAutomaticReleasePreserveCashAndHistory()
    {
        var clock = new PlanningClock(January20);
        using var app = await NewAppAsync(clock);
        var s = await SetupAsync(app, opening: 100m);
        var first = await NewGoal(app, s, "Reforma", 200m);
        var second = await NewGoal(app, s, "Viagem", 140m);
        Assert.Equal(CatalogOutcome.Success, (await Reserve(app, s, first, 50m)).Outcome);
        clock.MoveTo(January20.AddDays(1));
        Assert.Equal(CatalogOutcome.Success, (await Reserve(app, s, second, 30m)).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await Reserve(app, s, second, 21m)).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await Reserve(app, s, second, 31m, ReservationKind.Withdrawal)).Outcome);
        var before = await Dash(app, s);
        Assert.Equal(100m, before.Projection.RealizedBalance);
        Assert.Equal(80m, before.Reserved);
        Assert.Equal(20m, before.Available);
        Assert.Equal(0m, before.Selected.Expense);
        Assert.Equal(100m, before.Projection.Days[^1].Balance);

        var expense = Success(await RecordAsync(app, s, s.Account, s.Categories["Alimentação"], 50m, January20.AddDays(1), true));
        var travel = await Goal(app, s, second, January20.AddDays(1));
        Assert.Equal(0m, travel.Overview.Saved);
        Assert.Contains(travel.History, row => row.Movement.Kind == ReservationKind.CashRelease &&
            row.Movement.OperationId == expense && row.Movement.Amount == -30m);
        Assert.Equal(50m, (await Goal(app, s, first, January20.AddDays(1))).Overview.Saved);
        var after = await Dash(app, s);
        Assert.Equal(50m, after.Projection.RealizedBalance);
        Assert.Equal(50m, after.Reserved);
        Assert.Equal(0m, after.Available);
        Assert.Equal(50m, after.Projection.Days[^1].Balance);

        Assert.Equal(CatalogOutcome.Success, (await Reserve(app, s, first, 20m, ReservationKind.Withdrawal)).Outcome);
        var renovation = await Goal(app, s, first, January20.AddDays(1));
        Assert.Equal(30m, renovation.Overview.Saved);
        Assert.Equal(.15m, renovation.Overview.Ratio);
        Assert.Equal(170m, renovation.Overview.MonthlyRequired(January20));
        Assert.Equal(20m, (await Dash(app, s)).Available);
        Assert.Equal(50m, (await Dash(app, s)).Selected.Expense);
    }

    [PostgreSqlFact]
    public async Task ConcurrentContributionsCannotReuseCashAndFailedPostingRollsBackItsRelease()
    {
        using var app = await NewAppAsync(new PlanningClock(January20));
        var s = await SetupAsync(app, opening: 100m);
        var one = await NewGoal(app, s, "Primeira", 100m);
        var two = await NewGoal(app, s, "Segunda", 100m);
        var keys = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var results = await Task.WhenAll(Reserve(app, s, one, 70m, key: keys[0]), Reserve(app, s, two, 70m, key: keys[1]));
        Assert.Single(results, r => r.Outcome == CatalogOutcome.Invalid);
        var winner = Array.FindIndex(results, result => result.Outcome == CatalogOutcome.Success);
        Assert.True(winner >= 0);
        var id = winner == 0 ? one : two;
        Assert.Equal(CatalogOutcome.Success, (await Reserve(app, s, id, 70.00m, key: keys[winner])).Outcome);
        Assert.Equal(CatalogOutcome.Conflict, (await Reserve(app, s, id, 69m, key: keys[winner])).Outcome);

        await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION cf_test_reserve_failure() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.tipo = 3 THEN RAISE EXCEPTION 'falha de reserva simulada'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER cf_test_reserve_failure BEFORE INSERT ON movimento_reserva
            FOR EACH ROW EXECUTE FUNCTION cf_test_reserve_failure();
            """));
        var key = Guid.NewGuid();
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() =>
                RecordAsync(app, s, s.Account, s.Categories["Alimentação"], 50m, January20, true, key));
            var original = await Dash(app, s);
            Assert.Equal(100m, original.Projection.RealizedBalance);
            Assert.Equal(70m, original.Reserved);
            Assert.Single((await Goal(app, s, id, January20)).History);
        }
        finally
        {
            await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER cf_test_reserve_failure ON movimento_reserva; DROP FUNCTION cf_test_reserve_failure();"));
        }
        Success(await RecordAsync(app, s, s.Account, s.Categories["Alimentação"], 50m, January20, true, key));
        Success(await RecordAsync(app, s, s.Account, s.Categories["Alimentação"], 50m, January20, true, key));
        var history = await Goal(app, s, id, January20);
        Assert.Equal(2, history.History.Count);
        Assert.Equal(50m, history.Overview.Saved);
    }

    [PostgreSqlFact]
    public async Task PlanningRoutesStoreRealDataAndProtectSpaceAndCsrf()
    {
        using var app = await NewAppAsync(new PlanningClock(January20));
        using var browser = app.NewBrowser();
        using var outsider = app.NewBrowser();
        var s = await SetupAsync(app, browser);
        var other = await SetupAsync(app, outsider);
        var budget = $"/espacos/{s.Space}/orcamentos";
        var goals = $"/espacos/{s.Space}/metas-financeiras";
        using var limit = await browser.GetAsync(budget + "/limite?periodo=2026-01");
        Assert.Contains("Definir limite", await TestApplication.HtmlAsync(limit));
        var csrf = await TestApplication.AntiforgeryAsync(browser, budget + "/limite?periodo=2026-01");
        using var saved = await TestApplication.PostAsync(browser, budget + "/limite", csrf,
            ("Form.Month", "2026-01"), ("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Amount", "800,00"));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        using var budgetPage = await browser.GetAsync(saved.Headers.Location);
        Assert.Contains("800,00", await TestApplication.HtmlAsync(budgetPage));
        var editor = budget + "/limite?periodo=2026-01&editar=true";
        using var updated = await TestApplication.PostAsync(browser, budget + "/limite",
            await TestApplication.AntiforgeryAsync(browser, editor), ("Form.Month", "2026-01"), ("Form.Version", "1"),
            ("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Amount", "900,00"));
        Assert.Equal(HttpStatusCode.Redirect, updated.StatusCode);
        var revisions = (await ReadBudget(app, s, new(2026, 1, 1))).Revisions;
        Assert.Equal([900m, 800m], revisions.Select(r => r.Amount));

        using var created = await TestApplication.SubmitAsync(browser, goals + "/nova", ("Form.Name", "Reserva anual"),
            ("Form.Description", "Plano de teste"), ("Form.Deadline", "2026-12-20"), ("Form.Amount", "100,00"),
            ("Form.Priority", "3"), ("Form.RequestKey", Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var goalPath = created.Headers.Location!.OriginalString;
        using var noCsrf = await browser.PostAsync(goalPath + "/reserva/contribuir", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var contributed = await TestApplication.SubmitAsync(browser, goalPath + "/reserva/contribuir",
            ("Form.AccountId", s.Account.ToString()), ("Form.Amount", "50,01"), ("Form.RequestKey", Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Redirect, contributed.StatusCode);
        using var goal = await browser.GetAsync(goalPath);
        var html = await TestApplication.HtmlAsync(goal);
        Assert.Contains("50,01", html);
        Assert.Contains("Contribuição", html);
        using var denied = await outsider.GetAsync(goalPath);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var goalId = Guid.Parse(goalPath.Split('/').Last());
        Assert.Equal(CatalogOutcome.Invalid, (await Run<GoalService, CatalogResult>(app, service =>
            service.ChangeReserveAsync(s.Actor, s.Space, goalId, other.Account, Guid.NewGuid(), ReservationKind.Contribution, 1m, default))).Outcome);
        using var dashboard = await browser.GetAsync($"/espacos/{s.Space}");
        var dashboardHtml = await TestApplication.HtmlAsync(dashboard);
        Assert.Contains("Reserva anual", dashboardHtml);
        Assert.Contains("949,99", dashboardHtml);
    }

    [PostgreSqlFact]
    public async Task InvoiceSettlementReleasesReserveAndItsReversalRestoresOnlyFreeCash()
    {
        var clock = new PlanningClock(January20);
        using var app = await NewAppAsync(clock);
        var s = await SetupAsync(app, opening: 100m);
        var goal = await NewGoal(app, s, "Capacitação", 100m);
        Assert.Equal(CatalogOutcome.Success, (await Reserve(app, s, goal, 80m)).Outcome);
        var card = Success(await Run<CardEngine, CatalogResult>(app, service => service.SaveCardAsync(s.Actor, s.Space, null,
            Guid.NewGuid(), new("Cartão", CardBrand.Visa, 500m, 25, 7, s.Account, FinanceColor.Green, null), default)));
        Success(await Run<CardEngine, CatalogResult>(app, service => service.BuyAsync(s.Actor, s.Space, card, Guid.NewGuid(),
            new(s.Categories["Alimentação"], "Compra no cartão", January20, 50m, 1), default)));
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == s.Space && i.CardId == card)
            .Select(i => i.Id).SingleAsync());
        var paidOn = February.AddDays(6);
        clock.MoveTo(paidOn);
        Success(await Run<CardEngine, CatalogResult>(app, engine => engine.PayAsync(s.Actor, s.Space, card, invoice,
            Guid.NewGuid(), s.Account, 50m, paidOn, default)));
        var payment = await app.WithDatabaseAsync(db => db.CardInvoicePayments.Where(p => p.SpaceId == s.Space && p.InvoiceId == invoice)
            .Select(p => p.OperationId).SingleAsync());
        var released = Assert.Single((await Goal(app, s, goal, paidOn)).History,
            row => row.Movement.Kind == ReservationKind.CashRelease).Movement;
        Assert.Equal(-30m, released.Amount);
        Assert.Equal(payment, released.OperationId);
        Success(await Run<CardEngine, CatalogResult>(app, engine => engine.ReversePaymentAsync(s.Actor, s.Space, card, invoice,
            Guid.NewGuid(), payment, paidOn, default)));
        var dashboard = await Dash(app, s);
        Assert.Equal(100m, dashboard.Projection.RealizedBalance);
        Assert.Equal(50m, dashboard.Reserved);
        Assert.Equal(50m, dashboard.Available);
        Assert.Equal(50m, dashboard.Selected.Expense);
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

    private static async Task<Setup> SetupAsync(TestApplication app, HttpClient? provided = null, decimal opening = 1000m)
    {
        using var temporary = provided is null ? app.NewBrowser() : null;
        var browser = provided ?? temporary!;
        var address = TestApplication.NewAddress();
        var actor = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == actor).Select(s => s.Id).SingleAsync());
        var account = await NewAccount(app, actor, space, "Conta da casa", opening);
        var categories = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space).ToDictionaryAsync(c => c.Name, c => c.Id));
        return new(actor, space, account, categories);
    }

    private static async Task<Guid> NewAccount(TestApplication app, Guid actor, Guid space, string name, decimal amount) =>
        Success(await Run<AccountCatalog, CatalogResult>(app, accounts => accounts.CreateAsync(actor, space,
            new(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet), amount, new(2026, 1, 1), Guid.NewGuid(), default)));
    private static async Task<Guid> NewGoal(TestApplication app, Setup s, string name, decimal target) =>
        Success(await Run<GoalService, CatalogResult>(app, service => service.SaveAsync(s.Actor, s.Space, null, Guid.NewGuid(),
            0, new(name, null, target, January20.AddDays(10), GoalPriority.High), default)));
    private static Task<CatalogResult> Reserve(TestApplication app, Setup s, Guid goal, decimal amount,
        ReservationKind kind = ReservationKind.Contribution, Guid? key = null) =>
        Run<GoalService, CatalogResult>(app, service => service.ChangeReserveAsync(s.Actor, s.Space, goal, s.Account,
            key ?? Guid.NewGuid(), kind, amount, default));
    private static async Task<GoalDetails> Goal(TestApplication app, Setup s, Guid goal, DateOnly today) =>
        (await Run<GoalService, GoalDetails?>(app, service => service.DetailsAsync(s.Space, goal, today, 1, default)))!;
    private static async Task<FinancialDashboard> Dash(TestApplication app, Setup s) =>
        (await Run<DashboardQueries, FinancialDashboard?>(app, service => service.ReadAsync(s.Actor, s.Space, null, default)))!;
    private static Task<CatalogResult> RecordAsync(TestApplication app, Setup s, Guid account, Guid category, decimal amount,
        DateOnly date, bool realized, Guid? key = null) =>
        Run<MovementEngine, CatalogResult>(app, engine => engine.CreateAsync(s.Actor, s.Space, key ?? Guid.NewGuid(),
            new(CashOperationKind.Expense, account, null, category, "Despesa registrada", amount, 0m, date, date, null),
            realized ? CashStatus.Realized : CashStatus.Pending, realized ? date : null, false, default));
    private static async Task Limit(TestApplication app, Setup s, DateOnly month, Guid? category, decimal amount) =>
        Success(await Run<BudgetService, CatalogResult>(app, service => service.SetLimitAsync(s.Actor, s.Space, month,
            category, Guid.NewGuid(), 0, amount, default)));
    private static async Task<BudgetMonth> ReadBudget(TestApplication app, Setup s, DateOnly month) =>
        (await Run<BudgetService, BudgetMonth?>(app, service => service.ReadAsync(s.Actor, s.Space, month, default)))!;
    private static async Task<TResult> Run<TService, TResult>(TestApplication app, Func<TService, Task<TResult>> action) where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }
    private static Guid Success(CatalogResult result)
    {
        Assert.True(result.Outcome == CatalogOutcome.Success, result.Error ?? result.Outcome.ToString());
        return result.ResourceId!.Value;
    }
    private sealed record Setup(Guid Actor, Guid Space, Guid Account, Dictionary<string, Guid> Categories);
    private sealed class PlanningClock(DateOnly start) : TimeProvider
    {
        private long ticks = start.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void MoveTo(DateOnly date) => Interlocked.Exchange(ref ticks, date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks);
    }
}
