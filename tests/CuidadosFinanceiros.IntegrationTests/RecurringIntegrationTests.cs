using System.Net;
using System.Text.RegularExpressions;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class RecurringIntegrationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly January20 = new(2026, 1, 20);

    [PostgreSqlFact]
    public async Task ConcurrentGenerationAndCreationRetriesKeepOneOccurrencePerSequence()
    {
        var clock = new TestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var key = Guid.NewGuid();
        var input = CashRule(setup, new DateOnly(2026, 1, 31), 3);
        var creations = await Task.WhenAll(
            WithAsync<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(setup.Actor, setup.Space, key, input, default)),
            WithAsync<RecurringEngine, CatalogResult>(app, engine => engine.CreateAsync(setup.Actor, setup.Space, key,
                input with { Amount = 25.00m }, default)));
        Assert.All(creations, result => Assert.Equal(CatalogOutcome.Success, result.Outcome));
        var conflict = await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.CreateAsync(setup.Actor, setup.Space, key, input with { Amount = 26m }, default));
        Assert.Equal(CatalogOutcome.Conflict, conflict.Outcome);

        Assert.Equal(3, (await OccurrencesAsync(app, setup, key)).Count);
        var weekly = Guid.NewGuid();
        await CreateAsync(app, setup, weekly, input with
        {
            Schedule = new(January20.AddDays(92), null, 3, RecurrenceFrequency.Weekly, null)
        });
        Assert.Empty(await OccurrencesAsync(app, setup, weekly));
        clock.MoveTo(January20.AddDays(16));
        await Task.WhenAll(ProcessAsync(app, setup.Space), ProcessAsync(app, setup.Space), ProcessAsync(app, setup.Space));
        var rows = await OccurrencesAsync(app, setup, weekly);
        Assert.Equal([0, 1, 2], rows.Select(o => o.Occurrence.Ordinal));
        Assert.Equal(3, rows.Select(o => o.Occurrence.CashId).Distinct().Count());
        Assert.All(rows, o => Assert.Equal(CashStatus.Pending, o.Cash!.Status));
        Assert.Equal(100m, (await ProjectAsync(app, setup)).RealizedBalance);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => app.WithDatabaseAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO ocorrencia_recorrente SELECT * FROM ocorrencia_recorrente
                WHERE espaco_id = {setup.Space} AND serie_id = {weekly} AND sequencia = 0
                """)));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
    }

    [PostgreSqlFact]
    public async Task FutureEditAndCancellationKeepRealizedAndIndividualExceptions()
    {
        var start = new DateOnly(2026, 1, 31);
        var clock = new TestClock(start);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var key = Guid.NewGuid();
        var input = CashRule(setup, start, 4);
        await CreateAsync(app, setup, key, input);
        var before = await OccurrencesAsync(app, setup, key);
        var first = before[0].Cash!;
        var confirm = await WithAsync<MovementEngine, CatalogResult>(app, engine => engine.ConfirmAsync(setup.Actor,
            setup.Space, first.Id, Guid.NewGuid(), first.Version, 20m, start, default));
        Assert.Equal(CatalogOutcome.Success, confirm.Outcome);

        var exception = before[2].Occurrence;
        var editedDate = new DateOnly(2026, 3, 29);
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.EditOccurrenceAsync(setup.Actor, setup.Space, key, exception.Ordinal, exception.Version, 44.90m,
                editedDate, false, default))).Outcome);

        var future = input with { Amount = 30m, Schedule = input.Schedule with { Start = new(2026, 2, 28), Count = 3 } };
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.EditFutureAsync(setup.Actor, setup.Space, key, 1, 0, future, default))).Outcome);
        var changed = await OccurrencesAsync(app, setup, key);
        Assert.Equal(20m, changed[0].Cash!.Amount);
        Assert.Equal(CashStatus.Realized, changed[0].Cash!.Status);
        Assert.Equal(30m, changed[1].Cash!.Amount);
        Assert.Equal(before[1].Cash!.Id, changed[1].Cash!.Id);
        Assert.Equal(25m, changed[1].Cash!.OriginalExpectedAmount);
        Assert.Equal(editedDate, changed[2].Cash!.DueDate);
        Assert.Equal(44.90m, changed[2].Cash!.Amount);
        Assert.Equal(new DateOnly(2026, 4, 30), changed[3].Cash!.DueDate);
        Assert.Equal(80m, (await ProjectAsync(app, setup)).RealizedBalance);

        var revisionCount = await app.WithDatabaseAsync(db => db.RecurrenceRevisions.CountAsync(r => r.SeriesId == key));
        Assert.Equal(2, revisionCount);
        Assert.Equal(CatalogOutcome.Success, (await ChangeStateAsync(app, setup, key, 1, RecurrenceState.Cancelled)).Outcome);
        await ProcessAsync(app, setup.Space);
        var ended = await OccurrencesAsync(app, setup, key);
        Assert.Equal([CashStatus.Realized, CashStatus.Cancelled, CashStatus.Pending, CashStatus.Cancelled],
            ended.Select(o => o.Cash!.Status));
        Assert.Equal(35.10m, (await ProjectAsync(app, setup)).Days[^1].Balance);
        Assert.Equal(CatalogOutcome.Invalid, (await ChangeStateAsync(app, setup, key, 2, RecurrenceState.Active)).Outcome);
    }

    [PostgreSqlFact]
    public async Task ResumeRecoversMissedDatesWithoutRecreatingSkippedOccurrences()
    {
        var clock = new TestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var key = Guid.NewGuid();
        var input = CashRule(setup, January20.AddDays(1), 4) with
        {
            Kind = RecurrenceKind.Income, CategoryId = setup.Income, Description = "Receita variável"
        };
        await CreateAsync(app, setup, key, input);
        var before = await OccurrencesAsync(app, setup, key);
        var first = before[0].Occurrence;
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.EditOccurrenceAsync(setup.Actor, setup.Space, key, 0, first.Version, 0m, default, true, default))).Outcome);
        Assert.Equal(CatalogOutcome.Success, (await ChangeStateAsync(app, setup, key, 0, RecurrenceState.Paused)).Outcome);
        Assert.Equal(100m, (await ProjectAsync(app, setup)).Days[^1].Balance);
        clock.MoveTo(new(2026, 4, 22));
        await ProcessAsync(app, setup.Space);
        Assert.Equal(3, (await OccurrencesAsync(app, setup, key)).Count);
        Assert.Equal(CatalogOutcome.Success, (await ChangeStateAsync(app, setup, key, 1, RecurrenceState.Active)).Outcome);
        await ProcessAsync(app, setup.Space);
        var resumed = await OccurrencesAsync(app, setup, key);
        Assert.Equal("Pulada", resumed[0].Status);
        Assert.Equal(4, resumed.Count);
        Assert.Equal(before[1].Cash!.Id, resumed[1].Cash!.Id);
        Assert.All(resumed.Skip(1), o => Assert.Equal(CashStatus.Pending, o.Cash!.Status));
        var projection = await ProjectAsync(app, setup);
        Assert.Equal(100m, projection.RealizedBalance);
        Assert.Equal(175m, projection.Days[0].Balance);
        Assert.Equal(3, projection.Days[0].Entries.Count);
    }

    [PostgreSqlFact]
    public async Task WorkerRollsBackAWholeBatchAndRetriesFromPersistedProgress()
    {
        var clock = new TestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var key = Guid.NewGuid();
        var input = CashRule(setup, January20, null) with
        {
            Schedule = new(January20, null, null, RecurrenceFrequency.CustomDays, 1)
        };
        await CreateAsync(app, setup, key, input);
        Assert.Equal(91, (await OccurrencesAsync(app, setup, key)).Count);
        clock.MoveTo(January20.AddDays(280));
        await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION cf_test_recurrence_fail() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.sequencia = 95 THEN RAISE EXCEPTION 'falha simulada'; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER cf_test_recurrence_fail BEFORE INSERT ON ocorrencia_recorrente
            FOR EACH ROW EXECUTE FUNCTION cf_test_recurrence_fail();
            """));
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => ProcessAsync(app, setup.Space));
            Assert.Equal(91, (await OccurrencesAsync(app, setup, key)).Count);
            Assert.Equal(91, await app.WithDatabaseAsync(db => db.CashOperations.CountAsync(o => o.SpaceId == setup.Space &&
                o.Status == CashStatus.Pending)));
            Assert.Equal(91, await app.WithDatabaseAsync(db => db.RecurringSeries.Where(s => s.SpaceId == setup.Space &&
                s.Id == key).Select(s => s.NextOrdinal).SingleAsync()));
            Assert.True((await ProjectAsync(app, setup)).ProcessingPending);
        }
        finally
        {
            await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER cf_test_recurrence_fail ON ocorrencia_recorrente; DROP FUNCTION cf_test_recurrence_fail();"));
        }
        Assert.True((await ProjectAsync(app, setup)).ProcessingPending);
        Assert.True((await ProjectAsync(app, setup)).ProcessingPending);
        Assert.False((await ProjectAsync(app, setup)).ProcessingPending);
        var rows = await OccurrencesAsync(app, setup, key, 500);
        Assert.Equal(Enumerable.Range(0, 371), rows.Select(o => o.Occurrence.Ordinal));
    }

    [PostgreSqlFact]
    public async Task CardForecastMovesFromEstimateToInvoiceOnceAndKeepsCashUntilPaying()
    {
        var clock = new TestClock(January20);
        using var app = await CreateAppAsync(clock);
        using var browser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var cardResult = await WithAsync<CardEngine, CatalogResult>(app, engine => engine.SaveCardAsync(setup.Actor,
            setup.Space, null, Guid.NewGuid(), new CardProfile("Cartão da casa", CardBrand.Visa, 200m, 25, 7,
                setup.Account, FinanceColor.Green, "0185"), default));
        var card = cardResult.ResourceId!.Value;
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.BuyAsync(
            setup.Actor, setup.Space, card, Guid.NewGuid(), new(setup.Expense, "Compra manual", January20, 7m, 1), default))).Outcome);
        var key = Guid.NewGuid();
        await CreateAsync(app, setup, key, CashRule(setup, January20, 2) with
        {
            Kind = RecurrenceKind.Card, AccountId = null, CardId = card, Subscription = true, Description = "Assinatura teste"
        });

        var invoiceRow = await app.WithDatabaseAsync(db => db.CardInvoices.SingleAsync(i => i.SpaceId == setup.Space));
        var bill = new DateOnly(2026, 2, 7);
        Assert.Equal(bill, invoiceRow.DueDate);
        var route = $"/espacos/{setup.Space}/cartoes/{card}/faturas/{invoiceRow.Id}";
        using var invoice = await browser.GetAsync(route);
        Assert.Contains("Assinatura teste", await TestApplication.HtmlAsync(invoice));
        var pre = await ProjectAsync(app, setup);
        Assert.Equal(100m, pre.RealizedBalance);
        var estimated = Assert.Single(pre.Days.Single(d => d.Date == bill).Entries);
        Assert.Equal(-32m, estimated.Amount);
        Assert.Equal(25m, estimated.RecurringCardAmount);
        Assert.Equal(1, await app.WithDatabaseAsync(db => db.CardPurchases.CountAsync(p => p.SpaceId == setup.Space)));

        var row = (await OccurrencesAsync(app, setup, key))[0].Occurrence;
        var confirmation = $"/espacos/{setup.Space}/recorrencias/{key}/ocorrencias/0/confirmar";
        var csrf = await TestApplication.AntiforgeryAsync(browser, confirmation);
        var posted = TestApplication.PostAsync(browser, confirmation, csrf, ("Form.Version", row.Version.ToString()),
            ("Form.Amount", "23,95"), ("Form.Date", "2026-01-20"));
        var duplicate = WithAsync<RecurringEngine, CatalogResult>(app, engine => engine.ConfirmCardAsync(setup.Actor, setup.Space,
            key, 0, row.Version, 23.95m, January20, default));
        using var confirmed = await posted;
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        Assert.Equal(CatalogOutcome.Success, (await duplicate).Outcome);
        Assert.Equal(2, await app.WithDatabaseAsync(db => db.CardPurchases.CountAsync(p => p.SpaceId == setup.Space)));
        var after = await ProjectAsync(app, setup);
        Assert.Equal(100m, after.RealizedBalance);
        var booked = Assert.Single(after.Days.Single(d => d.Date == bill).Entries);
        Assert.Equal(-30.95m, booked.Amount);
        Assert.Equal(0m, booked.RecurringCardAmount);
        Assert.Equal(-25m, Assert.Single(after.Days.Single(d => d.Date == new DateOnly(2026, 3, 7)).Entries).Amount);

        clock.MoveTo(new(2026, 2, 7));
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.PayAsync(setup.Actor,
            setup.Space, card, invoiceRow.Id, Guid.NewGuid(), setup.Account, 30.95m, bill, default))).Outcome);
        var paid = await ProjectAsync(app, setup);
        Assert.Equal(69.05m, paid.RealizedBalance);
        Assert.Empty(paid.Days[0].Entries);
    }

    [PostgreSqlFact]
    public async Task HttpFormsReachRealSpaceAndRejectMissingCsrfAndForeignSpace()
    {
        using var app = await CreateAppAsync(new TestClock(January20));
        using var browser = app.NewBrowser();
        using var outsiderBrowser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var other = await SetupAsync(app, outsiderBrowser);
        var route = $"/espacos/{setup.Space}/recorrencias";
        using var nav = await browser.GetAsync($"/espacos/{setup.Space}/interface/recorrencias");
        Assert.Equal(route, nav.Headers.Location!.OriginalString);
        using var editor = await browser.GetAsync(route + "/nova");
        Assert.Contains($"action=\"{route}/nova\"", await TestApplication.HtmlAsync(editor));
        using var missingToken = await browser.PostAsync(route + "/nova", new StringContent(""));
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var created = await TestApplication.SubmitAsync(browser, route + "/nova",
            ("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Description", "Internet da casa"),
            ("Form.Amount", "19,90"), ("Form.Kind", "2"), ("Form.Subscription", "true"), ("Form.Frequency", "3"),
            ("Form.Start", "2026-01-31"), ("Form.End", "2026-02-28"), ("Form.Count", "2"),
            ("Form.AccountId", setup.Account.ToString()), ("Form.CategoryId", setup.Expense.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var details = created.Headers.Location!.OriginalString;
        using var index = await browser.GetAsync(route);
        Assert.Contains("Internet da casa", await TestApplication.HtmlAsync(index));
        using var detailPage = await browser.GetAsync(details);
        Assert.Contains("Assinatura", await TestApplication.HtmlAsync(detailPage));
        using var denied = await outsiderBrowser.GetAsync(details);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var projection = $"/espacos/{setup.Space}/projecao";
        using var projected = await browser.GetAsync(projection);
        Assert.Contains("60,20", await TestApplication.HtmlAsync(projected));
        using var foreignAccount = await browser.GetAsync(projection + $"?conta={other.Account}");
        Assert.Equal(HttpStatusCode.NotFound, foreignAccount.StatusCode);

        var edit = details + "/futuras";
        using var future = await browser.GetAsync(edit);
        var html = await TestApplication.HtmlAsync(future);
        var save = Regex.Match(html, "action=\"([^\"]+/futuras/0)\"").Groups[1].Value;
        Assert.NotEmpty(save);
        using var changed = await TestApplication.PostAsync(browser, save, await TestApplication.AntiforgeryAsync(browser, edit),
            ("Form.Version", "0"), ("Form.Description", "Internet reajustada"), ("Form.Amount", "22,00"),
            ("Form.Kind", "2"), ("Form.Frequency", "3"), ("Form.Start", "2026-01-31"), ("Form.Count", "2"),
            ("Form.AccountId", setup.Account.ToString()), ("Form.CategoryId", setup.Expense.ToString()));
        Assert.Equal(HttpStatusCode.Redirect, changed.StatusCode);
        using var updated = await browser.GetAsync(projection);
        Assert.Contains("56,00", await TestApplication.HtmlAsync(updated));
    }

    [PostgreSqlFact]
    public async Task PausedForecastProtectsItsAccountAndDatabaseRejectsCrossSpaceReferences()
    {
        using var app = await CreateAppAsync(new TestClock(January20));
        var setup = await SetupAsync(app);
        var other = await SetupAsync(app);
        var empty = await WithAsync<AccountCatalog, CatalogResult>(app, catalog => catalog.CreateAsync(setup.Actor, setup.Space,
            new("Conta de assinatura", AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            0m, January20, Guid.NewGuid(), default));
        var account = empty.ResourceId!.Value;
        var input = CashRule(setup, January20.AddDays(1), 1) with { AccountId = account, Amount = FinancialAmount.Maximum };
        var key = Guid.NewGuid();
        Assert.Equal(CatalogOutcome.Invalid, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.CreateAsync(setup.Actor, setup.Space, key, input with { AccountId = other.Account }, default))).Outcome);
        Assert.Equal(CatalogOutcome.Invalid, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.CreateAsync(setup.Actor, setup.Space, key, input with { CategoryId = other.Expense }, default))).Outcome);
        await CreateAsync(app, setup, key, input);
        Assert.Equal(FinancialAmount.Maximum, Assert.Single(await OccurrencesAsync(app, setup, key)).Cash!.Amount);
        var foreign = await Assert.ThrowsAsync<PostgresException>(() => app.WithDatabaseAsync(db =>
            db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE versao_serie SET conta_id = {other.Account} WHERE espaco_id = {setup.Space} AND serie_id = {key}
                """)));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, foreign.SqlState);
        Assert.Equal(CatalogOutcome.Success, (await ChangeStateAsync(app, setup, key, 0, RecurrenceState.Paused)).Outcome);
        var archive = await WithAsync<AccountCatalog, CatalogResult>(app, catalog => catalog.ArchiveAsync(setup.Actor,
            setup.Space, account, default));
        Assert.Equal(CatalogOutcome.Invalid, archive.Outcome);
        Assert.Contains("previsões recorrentes", archive.Error);
        Assert.Equal(CatalogOutcome.Success, (await ChangeStateAsync(app, setup, key, 1, RecurrenceState.Cancelled)).Outcome);
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<AccountCatalog, CatalogResult>(app, catalog =>
            catalog.ArchiveAsync(setup.Actor, setup.Space, account, default))).Outcome);
    }

    [PostgreSqlFact]
    public async Task ProjectionAppliesCardCreditOnceBeforeAndAfterActualCarry()
    {
        var clock = new TestClock(January20);
        using var app = await CreateAppAsync(clock);
        var setup = await SetupAsync(app);
        var card = (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.SaveCardAsync(setup.Actor, setup.Space,
            null, Guid.NewGuid(), new CardProfile("Cartão com crédito", CardBrand.Visa, 200m, 25, 7,
                null, FinanceColor.Green, null), default))).ResourceId!.Value;
        var purchase = (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.BuyAsync(setup.Actor, setup.Space,
            card, Guid.NewGuid(), new(setup.Expense, "Compra para estorno", January20, 30m, 1), default))).ResourceId!.Value;
        var invoice = await app.WithDatabaseAsync(db => db.CardInvoices.Where(i => i.SpaceId == setup.Space).SingleAsync());
        clock.MoveTo(new(2026, 2, 7));
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.PayAsync(
            setup.Actor, setup.Space, card, invoice.Id, Guid.NewGuid(), setup.Account, 30m, new(2026, 2, 7), default))).Outcome);
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<CardEngine, CatalogResult>(app, engine => engine.RefundAsync(
            setup.Actor, setup.Space, card, purchase, Guid.NewGuid(), 12m, new(2026, 2, 7), "Estorno de teste", default))).Outcome);
        await CreateAsync(app, setup, Guid.NewGuid(), CashRule(setup, new(2026, 3, 1), 1) with
        {
            Kind = RecurrenceKind.Card, AccountId = null, CardId = card
        });
        var before = await ProjectAsync(app, setup);
        Assert.Equal(70m, before.RealizedBalance);
        Assert.Equal(57m, before.Days[^1].Balance);
        Assert.Equal(-13m, Assert.Single(before.Unassigned).Amount);

        clock.MoveTo(new(2026, 2, 26));
        await WithAsync<CardBilling, bool>(app, async billing =>
        {
            await billing.CloseCardAsync(setup.Space, card, clock.GetUtcNow(), default);
            return true;
        });
        var after = await ProjectAsync(app, setup);
        Assert.Equal(57m, after.Days[^1].Balance);
        Assert.Equal(new DateOnly(2026, 4, 7), Assert.Single(after.Unassigned).Date);
        var selected = await WithAsync<ProjectionQueries, BalanceProjection?>(app, query =>
            query.CalculateAsync(setup.Actor, setup.Space, [setup.Account], default));
        Assert.Equal(70m, selected!.Days[^1].Balance);
        Assert.Equal(-13m, Assert.Single(selected.Unassigned).Amount);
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

    private static async Task<Setup> SetupAsync(TestApplication app, HttpClient? interactive = null)
    {
        using var temporary = interactive is null ? app.NewBrowser() : null;
        var browser = interactive ?? temporary!;
        var address = TestApplication.NewAddress();
        var actor = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == actor)
            .Select(s => s.Id).SingleAsync());
        var account = await WithAsync<AccountCatalog, CatalogResult>(app, catalog => catalog.CreateAsync(actor, space,
            new("Conta de teste", AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            100m, January20.AddDays(-1), Guid.NewGuid(), default));
        Assert.Equal(CatalogOutcome.Success, account.Outcome);
        var categories = await app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space &&
            (c.Name == "Alimentação" || c.Name == "Salário")).ToDictionaryAsync(c => c.Kind, c => c.Id));
        return new(actor, space, account.ResourceId!.Value, categories[CategoryKind.Expense], categories[CategoryKind.Income]);
    }

    private static RecurrenceInput CashRule(Setup setup, DateOnly start, int? count) => new(
        RecurrenceKind.Expense, false, "Previsão de teste", 25m, setup.Expense, setup.Account, null,
        new(start, null, count, RecurrenceFrequency.Monthly, null));

    private static async Task CreateAsync(TestApplication app, Setup setup, Guid key, RecurrenceInput input) =>
        Assert.Equal(CatalogOutcome.Success, (await WithAsync<RecurringEngine, CatalogResult>(app, engine =>
            engine.CreateAsync(setup.Actor, setup.Space, key, input, default))).Outcome);

    private static Task<CatalogResult> ChangeStateAsync(TestApplication app, Setup setup, Guid key, int version, RecurrenceState state) =>
        WithAsync<RecurringEngine, CatalogResult>(app, engine => engine.ChangeStateAsync(setup.Actor, setup.Space, key, version, state, default));

    private static async Task ProcessAsync(TestApplication app, Guid space)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RecurringEngine>().ProcessSpaceAsync(space, default);
    }

    private static async Task<IReadOnlyList<RecurringOccurrenceView>> OccurrencesAsync(TestApplication app, Setup setup,
        Guid id, int size = 100)
    {
        var result = await WithAsync<RecurringQueries, List<RecurringOccurrenceView>>(app,
            query => query.OccurrencesAsync(setup.Space, id, 0, size, default));
        return result.OrderBy(o => o.Occurrence.Ordinal).ToArray();
    }

    private static async Task<BalanceProjection> ProjectAsync(TestApplication app, Setup setup) =>
        (await WithAsync<ProjectionQueries, BalanceProjection?>(app, queries => queries.CalculateAsync(setup.Actor, setup.Space, [], default)))!;

    private static async Task<TResult> WithAsync<TService, TResult>(TestApplication app, Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private sealed record Setup(Guid Actor, Guid Space, Guid Account, Guid Expense, Guid Income);

    private sealed class TestClock(DateOnly start) : TimeProvider
    {
        private long ticks = start.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks;
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);
        public void MoveTo(DateOnly next) => Interlocked.Exchange(ref ticks, next.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc).Ticks);
    }
}
