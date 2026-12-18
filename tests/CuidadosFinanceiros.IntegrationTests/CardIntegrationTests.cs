using System.Collections.Concurrent;
using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class CardIntegrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly January20 = new(2026, 1, 20);

    [PostgreSqlFact]
    public async Task FailedAutomaticClosureDoesNotDelayAnotherSpace()
    {
        var clock = new TickingClock(January20);
        using var app = await CreateAppAsync(clock);
        var first = await SetupAsync(app);
        var second = await SetupAsync(app);
        var firstCard = await NewCardAsync(app, first);
        var secondCard = await NewCardAsync(app, second);
        await BuyAsync(app, first, firstCard, 30m, 1, January20);
        await BuyAsync(app, second, secondCard, 40m, 1, January20);
        var ordered = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == first.Space || i.SpaceId == second.Space)
            .OrderBy(i => i.SpaceId).Select(i => i.Id).ToListAsync());
        Assert.Equal(2, ordered.Count);

        await app.WithDatabaseAsync(async db =>
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE audit_blocked_invoice (id uuid PRIMARY KEY);
                CREATE FUNCTION audit_refuse_close() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.fechada_em IS NOT NULL AND EXISTS (SELECT FROM audit_blocked_invoice WHERE id = NEW.id) THEN
                        RAISE EXCEPTION 'Falha fictícia de fechamento';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER audit_refuse_close BEFORE UPDATE ON fatura_cartao
                    FOR EACH ROW EXECUTE FUNCTION audit_refuse_close();
                """);
            return await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO audit_blocked_invoice VALUES ({ordered[0]})");
        });

        clock.MoveTo(new DateOnly(2026, 2, 1));
        clock.Tick();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            while (!await app.WithDatabaseAsync(db => db.CardInvoices.AnyAsync(i =>
                i.Id == ordered[1] && (i.ClosedTotal == 30m || i.ClosedTotal == 40m), timeout.Token)))
                await Task.Delay(50, timeout.Token);
            Assert.Null(await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.Id == ordered[0]).Select(i => i.ClosedAt).SingleAsync()));
        }
        finally
        {
            await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER audit_refuse_close ON fatura_cartao;
                DROP FUNCTION audit_refuse_close();
                DROP TABLE audit_blocked_invoice;
                """));
        }
    }

    [PostgreSqlFact]
    public async Task CardLifecycleDistributesByDueMonthAndPaysExactlyOnce()
    {
        var clock = new CardTestClock(January20);
        using var app = await CreateAppAsync(clock);
        using var browser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var root = $"/espacos/{setup.Space}/cartoes";

        using var registered = await TestApplication.SubmitAsync(browser, root + "/novo",
            ("Form.Name", "Cartão da casa"), ("Form.Brand", "2"), ("Form.Limit", "1.000,00"),
            ("Form.CloseDay", "25"), ("Form.DueDay", "7"), ("Form.Color", "2"), ("Form.LastFour", "5412"),
            ("Form.DefaultAccountId", setup.Account.ToString()), ("Form.RequestKey", Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Redirect, registered.StatusCode);
        var cardPath = registered.Headers.Location!.OriginalString;
        var cardId = Guid.Parse(cardPath.Split('/').Last());

        using var bought = await TestApplication.SubmitAsync(browser, cardPath + "/compras/nova",
            ("Form.Description", "Compra parcelada"), ("Form.Total", "100,00"), ("Form.Installments", "3"),
            ("Form.CategoryId", setup.Category.ToString()), ("Form.Date", "2026-01-16"),
            ("Form.RequestKey", Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Redirect, bought.StatusCode);

        using var cardPage = await browser.GetAsync(cardPath);
        var cardHtml = await TestApplication.HtmlAsync(cardPage);
        Assert.Contains("Limite disponível", cardHtml);
        Assert.Contains("900,00", cardHtml);
        Assert.Contains("02/2026", cardHtml);
        Assert.Contains("Compra parcelada", cardHtml);
        using var purchasePage = await browser.GetAsync(bought.Headers.Location);
        var purchaseHtml = await TestApplication.HtmlAsync(purchasePage);
        Assert.Contains("16/01/2026", purchaseHtml);
        Assert.Contains("33,34", purchaseHtml);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<CardQueries>();
            var commitments = await queries.MonthlyCommitmentsAsync(setup.Space, cardId, default);
            Assert.Equal([new DateOnly(2026, 2, 1), new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1)],
                commitments.Select(item => item.Month));
            Assert.Equal([33.34m, 33.33m, 33.33m], commitments.Select(item => item.Amount));
        }
        Assert.Equal(1000m, await BalanceAsync(app, setup.Space, setup.Account));

        var first = await InvoiceIdAsync(app, setup.Space, cardId, new DateOnly(2026, 2, 7));
        var at = new DateOnly(2026, 2, 8);
        clock.MoveTo(at);
        using var login = await TestApplication.LoginAsync(browser, setup.Address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var billRoute = cardPath + "/faturas/" + first;
        using var late = await browser.GetAsync(billRoute);
        var lateHtml = await TestApplication.HtmlAsync(late);
        Assert.Contains("Atrasada", lateHtml);
        Assert.Contains("Compra parcelada", lateHtml);

        using var form = await browser.GetAsync(billRoute + "/acao/pagar");
        var formHtml = await TestApplication.HtmlAsync(form);
        Assert.Contains("Registrar pagamento integral", formHtml);
        Assert.Contains($"action=\"{billRoute}/acao/pagar\"", formHtml);
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        var csrf = await TestApplication.AntiforgeryAsync(browser, billRoute + "/acao/pagar");
        var browserPayment = TestApplication.PostAsync(browser, billRoute + "/acao/pagar", csrf,
            ("Form.RequestKey", firstKey.ToString()), ("Form.AccountId", setup.Account.ToString()),
            ("Form.Amount", "33,34"), ("Form.Date", at.ToString("yyyy-MM-dd")));
        var concurrent = await RunAsync(app, engine => engine.PayAsync(setup.Actor, setup.Space, cardId, first,
            secondKey, setup.Account, 33.34m, at, default));
        using var httpAttempt = await browserPayment;
        var browserAccepted = httpAttempt.StatusCode == HttpStatusCode.Redirect;
        Assert.Equal(browserAccepted ? CatalogOutcome.Conflict : CatalogOutcome.Success, concurrent.Outcome);
        if (!browserAccepted) Assert.Equal(HttpStatusCode.Conflict, httpAttempt.StatusCode);
        var accepted = browserAccepted ? firstKey : secondKey;
        Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, engine => engine.PayAsync(setup.Actor,
            setup.Space, cardId, first, accepted, setup.Account, 33.34m, at, default))).Outcome);
        Assert.Equal(966.66m, await BalanceAsync(app, setup.Space, setup.Account));
        var operationId = await app.WithDatabaseAsync(async db =>
        {
            var payment = await db.CardInvoicePayments.SingleAsync(p => p.SpaceId == setup.Space && p.InvoiceId == first);
            var operation = await db.CashOperations.SingleAsync(o => o.SpaceId == setup.Space && o.Id == payment.OperationId);
            Assert.Equal(CashOperationKind.InvoicePayment, operation.Kind);
            Assert.Null(operation.CategoryId);
            Assert.Equal(33.34m, (await db.CardInvoices.SingleAsync(i => i.SpaceId == setup.Space && i.Id == first)).ClosedTotal);
            return operation.Id;
        });
        using var paid = await browser.GetAsync(billRoute);
        var paidHtml = await TestApplication.HtmlAsync(paid);
        Assert.Contains("Histórico de pagamentos", paidHtml);
        Assert.Contains("Paga", paidHtml);
        using var afterPayment = await browser.GetAsync(cardPath);
        Assert.Contains("933,34", await TestApplication.HtmlAsync(afterPayment));
        using var account = await browser.GetAsync($"/espacos/{setup.Space}/contas/{setup.Account}");
        Assert.Contains("Pagamento de fatura", await TestApplication.HtmlAsync(account));

        Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, engine => engine.ReversePaymentAsync(setup.Actor,
            setup.Space, cardId, first, Guid.NewGuid(), operationId, at, default))).Outcome);
        Assert.Equal(1000m, await BalanceAsync(app, setup.Space, setup.Account));
        using var reopened = await browser.GetAsync(billRoute);
        var reopenedHtml = await TestApplication.HtmlAsync(reopened);
        Assert.Contains("Atrasada", reopenedHtml);
        Assert.Contains("Estornado em", reopenedHtml);
        using var afterReversal = await browser.GetAsync(cardPath);
        Assert.Contains("900,00", await TestApplication.HtmlAsync(afterReversal));
    }

    [PostgreSqlFact]
    public async Task RefundCreditCarriesOnceAndCancellationPreservesCancelledLines()
    {
        var clock = new CardTestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var card = await NewCardAsync(app, setup);
        var bought = await BuyAsync(app, setup, card, 80m, 1, January20);
        var cancelled = await BuyAsync(app, setup, card, 15m, 2, January20);
        Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, engine => engine.CancelAsync(setup.Actor, setup.Space,
            card, cancelled, Guid.NewGuid(), null, "Compra cancelada", default))).Outcome);
        Assert.Equal(2, await app.WithDatabaseAsync(db => db.CardInvoiceItems.CountAsync(i => i.SpaceId == setup.Space &&
            i.PurchaseId == cancelled && i.CancelledAt != null)));

        var refundDate = new DateOnly(2026, 1, 26);
        clock.MoveTo(refundDate);
        var key = Guid.NewGuid();
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, engine => engine.RefundAsync(setup.Actor, setup.Space,
                card, bought, key, 20m, refundDate, "Crédito recebido", default))).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await RunAsync(app, engine => engine.RefundAsync(setup.Actor, setup.Space,
            card, bought, Guid.NewGuid(), 61m, refundDate, "Acima do valor restante", default))).Outcome);
        var first = await InvoiceIdAsync(app, setup.Space, card, new DateOnly(2026, 2, 7));
        var older = await InvoiceIdAsync(app, setup.Space, card, new DateOnly(2026, 3, 7));

        var futureDate = new DateOnly(2026, 2, 26);
        clock.MoveTo(futureDate);
        await BuyAsync(app, setup, card, 50m, 1, new DateOnly(2026, 2, 22));
        await using var scope = app.Services.CreateAsyncScope();
        var billing = scope.ServiceProvider.GetRequiredService<CardBilling>();
        await billing.CloseCardAsync(setup.Space, card, clock.GetUtcNow(), default);
        await billing.CloseCardAsync(setup.Space, card, clock.GetUtcNow(), default);
        var queries = scope.ServiceProvider.GetRequiredService<CardQueries>();
        var cardView = (await queries.CardAsync(setup.Space, card, futureDate, default))!;
        Assert.Equal(80m, Assert.Single(cardView.Invoices, i => i.Id == first).Total);
        Assert.Equal(-20m, Assert.Single(cardView.Invoices, i => i.Id == older).Total);
        Assert.Equal(30m, Assert.Single(cardView.Invoices, i => i.Due == new DateOnly(2026, 4, 7)).Total);
        Assert.Equal(890m, cardView.Summary.Available);
        Assert.Equal(110m, cardView.Commitments.Sum(item => item.Amount));

        var refunds = await app.WithDatabaseAsync(db => db.CardInvoiceItems.CountAsync(item => item.SpaceId == setup.Space &&
            item.PurchaseId == bought && item.Kind == InvoiceItemKind.Refund));
        Assert.Equal(1, refunds);
        var detail = (await queries.PurchaseAsync(setup.Space, card, bought, futureDate, default))!;
        Assert.Equal(60m, detail.Refundable);
    }

    [PostgreSqlFact]
    public async Task FailedPaymentKeepsBothTheInvoiceAndCashUnchangedAndForeignAccountsAreRejected()
    {
        var clock = new CardTestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var outsider = await SetupAsync(app);
        var card = await NewCardAsync(app, setup);
        await BuyAsync(app, setup, card, 40m, 1, January20);
        clock.MoveTo(new DateOnly(2026, 1, 27));
        var date = new DateOnly(2026, 1, 27);
        var invoice = await InvoiceIdAsync(app, setup.Space, card, new DateOnly(2026, 2, 7));

        Assert.Equal(CatalogOutcome.Missing, (await RunAsync(app, engine => engine.PayAsync(outsider.Actor, setup.Space,
            card, invoice, Guid.NewGuid(), setup.Account, 40m, date, default))).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await RunAsync(app, engine => engine.PayAsync(setup.Actor, setup.Space,
            card, invoice, Guid.NewGuid(), outsider.Account, 40m, date, default))).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await RunAsync(app, engine => engine.PayAsync(setup.Actor, setup.Space,
            card, invoice, Guid.NewGuid(), setup.Account, 20m, date, default))).Outcome);

        await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION cf_test_payment_fail() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'falha de pagamento simulada';
            END $$;
            CREATE TRIGGER cf_test_payment_fail BEFORE INSERT ON pagamento_fatura_cartao
            FOR EACH ROW EXECUTE FUNCTION cf_test_payment_fail();
            """));
        var key = Guid.NewGuid();
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => RunAsync(app, engine =>
                engine.PayAsync(setup.Actor, setup.Space, card, invoice, key, setup.Account, 40m, date, default)));
            Assert.Equal(1000m, await BalanceAsync(app, setup.Space, setup.Account));
            Assert.False(await app.WithDatabaseAsync(db => db.CardCommands.AnyAsync(c => c.SpaceId == setup.Space && c.Key == key)));
            Assert.False(await app.WithDatabaseAsync(db => db.CashOperations.AnyAsync(o => o.SpaceId == setup.Space &&
                o.Kind == CashOperationKind.InvoicePayment)));
        }
        finally
        {
            await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER cf_test_payment_fail ON pagamento_fatura_cartao; DROP FUNCTION cf_test_payment_fail();"));
        }

        Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, engine => engine.PayAsync(setup.Actor, setup.Space,
            card, invoice, key, setup.Account, 40m, date, default))).Outcome);
        Assert.Equal(960m, await BalanceAsync(app, setup.Space, setup.Account));
    }

    private async Task<TestApplication> CreateAppAsync(TimeProvider clock)
    {
        var app = new TestApplication(database.ConnectionString, clock: clock);
        try
        {
            await app.WithDatabaseAsync(async db => { await db.Database.MigrateAsync(); return true; });
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    private static async Task<CardSetup> SetupAsync(TestApplication app, HttpClient? interactive = null)
    {
        using var internalBrowser = interactive is null ? app.NewBrowser() : null;
        var browser = interactive ?? internalBrowser!;
        var address = TestApplication.NewAddress();
        var actor = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == actor).Select(s => s.Id).SingleAsync());
        await using var scope = app.Services.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<AccountCatalog>().CreateAsync(actor, space,
            new AccountProfile("Conta para cartão", AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            1000m, January20.AddDays(-1), Guid.NewGuid(), default);
        Assert.Equal(CatalogOutcome.Success, created.Outcome);
        var category = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space && c.Name == "Alimentação")
            .Select(c => c.Id).SingleAsync());
        return new(actor, space, created.ResourceId!.Value, category, address);
    }

    private static async Task<Guid> NewCardAsync(TestApplication app, CardSetup setup)
    {
        var result = await RunAsync(app, engine => engine.SaveCardAsync(setup.Actor, setup.Space, null, Guid.NewGuid(),
            new CardProfile("Cartão teste", CardBrand.Visa, 1000m, 25, 7, setup.Account, FinanceColor.Green, "1852"), default));
        Assert.Equal(CatalogOutcome.Success, result.Outcome);
        return result.ResourceId!.Value;
    }

    private static async Task<Guid> BuyAsync(TestApplication app, CardSetup setup, Guid card, decimal amount, int count, DateOnly date)
    {
        var result = await RunAsync(app, engine => engine.BuyAsync(setup.Actor, setup.Space, card, Guid.NewGuid(),
            new PurchaseInput(setup.Category, "Compra teste", date, amount, count), default));
        Assert.Equal(CatalogOutcome.Success, result.Outcome);
        return result.ResourceId!.Value;
    }

    private static Task<Guid> InvoiceIdAsync(TestApplication app, Guid space, Guid card, DateOnly due) =>
        app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == space && i.CardId == card && i.DueDate == due)
            .Select(i => i.Id).SingleAsync());

    private static Task<decimal> BalanceAsync(TestApplication app, Guid space, Guid account) =>
        app.WithDatabaseAsync(db => db.CashMovements.Where(m => m.SpaceId == space && m.AccountId == account).SumAsync(m => m.Amount));

    private static async Task<CatalogResult> RunAsync(TestApplication app, Func<CardEngine, Task<CatalogResult>> action)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<CardEngine>());
    }

    private sealed record CardSetup(Guid Actor, Guid Space, Guid Account, Guid Category, string Address);

    private sealed class CardTestClock(DateOnly date) : TimeProvider
    {
        private long utcTicks = date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref utcTicks), TimeSpan.Zero);
        public void MoveTo(DateOnly next) => Interlocked.Exchange(ref utcTicks, next.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks);
    }

    private sealed class TickingClock(DateOnly date) : TimeProvider
    {
        private readonly CardTestClock clock = new(date);
        private readonly ConcurrentBag<ManualTimer> timers = new();

        public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
        public void MoveTo(DateOnly next) => clock.MoveTo(next);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state);
            timers.Add(timer);
            return timer;
        }

        public void Tick()
        {
            foreach (var timer in timers) timer.Tick();
        }

        private sealed class ManualTimer(TimerCallback callback, object? state) : ITimer
        {
            private bool disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period) => !disposed;
            public void Tick() { if (!disposed) callback(state); }
            public void Dispose() => disposed = true;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
