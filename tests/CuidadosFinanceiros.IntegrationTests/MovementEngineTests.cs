using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Infrastructure.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class MovementEngineTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static readonly DateOnly Day = new(2026, 2, 2);

    [PostgreSqlFact]
    public async Task HttpCreatesEditsAndConfirmsAPendingExpenseAndFiltersItsLedger()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var baseRoute = $"/espacos/{setup.Space}/movimentacoes";
        var expense = await CategoryAsync(app, setup.Space, CategoryKind.Expense);
        var createKey = Guid.NewGuid();
        using var blankForm = await browser.GetAsync(baseRoute + "/nova");
        Assert.DoesNotContain("style=\"display:none\"", await TestApplication.HtmlAsync(blankForm), StringComparison.OrdinalIgnoreCase);
        using var pending = await TestApplication.SubmitAsync(browser, baseRoute + "/nova",
            Fields(setup.Account, expense, "Compra de teste", "40,25", createKey));
        Assert.Equal(HttpStatusCode.Redirect, pending.StatusCode);
        var detail = pending.Headers.Location!.OriginalString;
        var id = Guid.Parse(detail.Split('/').Last());
        Assert.Equal(100m, await BalanceAsync(app, setup.Space, setup.Account));

        using var duplicate = await TestApplication.SubmitAsync(browser, baseRoute + "/nova",
            Fields(setup.Account, expense, "Compra legítima semelhante", "40,25", Guid.NewGuid()));
        var duplicateHtml = await TestApplication.HtmlAsync(duplicate);
        Assert.Contains("movimentação semelhante", duplicateHtml);
        Assert.Contains("validation-summary-errors", duplicateHtml);
        Assert.DoesNotContain("style=\"display:none\"", duplicateHtml, StringComparison.OrdinalIgnoreCase);

        using var edit = await TestApplication.SubmitAsync(browser, detail + "/editar",
            Fields(setup.Account, expense, "Compra revisada", "38,25", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        using var unconfirmed = await browser.GetAsync(detail);
        Assert.Contains("40,25", await TestApplication.HtmlAsync(unconfirmed));

        var path = detail + "/acao/confirmar";
        var csrf = await TestApplication.AntiforgeryAsync(browser, path);
        var key = Guid.NewGuid().ToString();
        (string, string)[] confirmation = [("Form.RequestKey", key), ("Form.Version", "1"),
            ("Form.Amount", "35,15"), ("Form.Date", Day.ToString("yyyy-MM-dd"))];
        var results = await Task.WhenAll(TestApplication.PostAsync(browser, path, csrf, confirmation),
            TestApplication.PostAsync(browser, path, csrf, confirmation));
        foreach (var response in results) { using (response) Assert.Equal(HttpStatusCode.Redirect, response.StatusCode); }

        using var stale = await TestApplication.PostAsync(browser, path, csrf, [("Form.RequestKey", Guid.NewGuid().ToString()), ("Form.Version", "1"), ("Form.Amount", "35,15"),
            ("Form.Date", Day.ToString("yyyy-MM-dd"))]);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(64.85m, await BalanceAsync(app, setup.Space, setup.Account));
        var count = await app.WithDatabaseAsync(db => db.CashMovements.CountAsync(m => m.SpaceId == setup.Space && m.OperationId == id));
        Assert.Equal(1, count);

        using var query = await browser.GetAsync(baseRoute + "?busca=revisada&tipo=4&situacao=2&ordem=2");
        Assert.Contains("Compra revisada", await TestApplication.HtmlAsync(query));
        using var empty = await browser.GetAsync(baseRoute + "?busca=sem%25resultado");
        Assert.Contains("Nenhuma movimentação encontrada", await TestApplication.HtmlAsync(empty));
        using var ledger = await browser.GetAsync($"/espacos/{setup.Space}/contas/{setup.Account}");
        var ledgerHtml = await TestApplication.HtmlAsync(ledger);
        Assert.Contains("Compra revisada", ledgerHtml);
        Assert.Contains("64,85", ledgerHtml);
    }

    [PostgreSqlFact]
    public async Task IncomeTransferFeeAndCancellationUseOneLedger()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var target = await NewAccountAsync(app, setup.Actor, setup.Space, "Destino", 20m);
        var incomeCategory = await CategoryAsync(app, setup.Space, CategoryKind.Income);
        var expenseCategory = await CategoryAsync(app, setup.Space, CategoryKind.Expense);
        var income = new CashEntry(CashOperationKind.Income, setup.Account, null, incomeCategory, "Recebimento", 22.40m, 0, Day, Day, null);
        var pending = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(),
            income, CashStatus.Pending, null, false, default));
        Assert.Equal(CatalogOutcome.Success, pending.Outcome);
        Assert.Equal(100m, await BalanceAsync(app, setup.Space, setup.Account));
        var confirmed = await RunAsync(app, motor => motor.ConfirmAsync(setup.Actor, setup.Space, pending.ResourceId!.Value,
            Guid.NewGuid(), 0, 25.40m, Day, default));
        Assert.Equal(CatalogOutcome.Success, confirmed.Outcome);

        var transfer = new CashEntry(CashOperationKind.Transfer, setup.Account, target, expenseCategory, "Transferência teste", 30m, 2.10m, Day, null, null);
        var moved = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(),
            transfer, CashStatus.Realized, Day, false, default));
        Assert.Equal(CatalogOutcome.Success, moved.Outcome);
        Assert.Equal(93.30m, await BalanceAsync(app, setup.Space, setup.Account));
        Assert.Equal(50m, await BalanceAsync(app, setup.Space, target));

        var toCancel = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(),
            income with { Amount = 9m, Description = "Recebimento cancelado" }, CashStatus.Pending, null, false, default));
        var cancelled = await RunAsync(app, motor => motor.CancelAsync(setup.Actor, setup.Space, toCancel.ResourceId!.Value, Guid.NewGuid(), 0, default));
        Assert.Equal(CatalogOutcome.Success, cancelled.Outcome);
        Assert.Equal(CashStatus.Cancelled, await app.WithDatabaseAsync(db => db.CashOperations.Where(o =>
            o.SpaceId == setup.Space && o.Id == toCancel.ResourceId).Select(o => o.Status).SingleAsync()));
        Assert.Equal(93.30m, await BalanceAsync(app, setup.Space, setup.Account));

        using var destinationLedger = await browser.GetAsync($"/espacos/{setup.Space}/contas/{target}");
        Assert.Contains("Transferência teste", await TestApplication.HtmlAsync(destinationLedger));

        var reverse = await RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, moved.ResourceId!.Value,
            Guid.NewGuid(), 30m, Day, "Transferência devolvida", default));
        Assert.Equal(CatalogOutcome.Success, reverse.Outcome);
        Assert.Equal(125.40m, await BalanceAsync(app, setup.Space, setup.Account));
        Assert.Equal(20m, await BalanceAsync(app, setup.Space, target));
    }

    [PostgreSqlFact]
    public async Task ConcurrentRefundsCannotExceedTheExpenseAndCorrectionKeepsAllRecords()
    {
        using var app = await CreateAppAsync();
        var setup = await SetupAsync(app);
        var expense = await CategoryAsync(app, setup.Space, CategoryKind.Expense);
        var entry = new CashEntry(CashOperationKind.Expense, setup.Account, null, expense, "Despesa inicial", 40m, 0, Day, null, null);
        var original = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(),
            entry, CashStatus.Realized, Day, false, default));
        var id = original.ResourceId!.Value;
        var firstKey = Guid.NewGuid();
        var secondKey = Guid.NewGuid();
        var refunds = await Task.WhenAll(
            RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, id, firstKey, 25m, Day, "Devolução", default)),
            RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, id, secondKey, 25m, Day, "Devolução", default)));
        var success = Assert.Single(refunds, result => result.Outcome == CatalogOutcome.Success);
        Assert.Single(refunds, result => result.Outcome == CatalogOutcome.Invalid);
        var acceptedKey = refunds[0] == success ? firstKey : secondKey;
        var retry = await RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, id, acceptedKey, 25m, Day, "Devolução", default));
        Assert.Equal(success, retry);
        Assert.Equal(85m, await BalanceAsync(app, setup.Space, setup.Account));

        var blocked = await RunAsync(app, motor => motor.EditAsync(setup.Actor, setup.Space, id, Guid.NewGuid(), 0,
            entry with { Amount = 20m }, Day, default));
        Assert.Equal(CatalogOutcome.Invalid, blocked.Outcome);
        var corrected = await RunAsync(app, motor => motor.EditAsync(setup.Actor, setup.Space, id, Guid.NewGuid(), 0,
            entry with { Amount = 30m, Description = "Despesa corrigida" }, Day, default));
        Assert.Equal(CatalogOutcome.Success, corrected.Outcome);
        Assert.NotEqual(id, corrected.ResourceId);
        Assert.Equal(95m, await BalanceAsync(app, setup.Space, setup.Account));
        var carry = await RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, corrected.ResourceId!.Value,
            Guid.NewGuid(), 6m, Day, "Acima do restante", default));
        Assert.Equal(CatalogOutcome.Invalid, carry.Outcome);

        var undo = await RunAsync(app, motor => motor.ReverseAsync(setup.Actor, setup.Space, success.ResourceId!.Value,
            Guid.NewGuid(), 25m, Day, "Devolução registrada por engano", default));
        Assert.Equal(CatalogOutcome.Success, undo.Outcome);
        Assert.Equal(70m, await BalanceAsync(app, setup.Space, setup.Account));
        var historical = await app.WithDatabaseAsync(db => db.CashOperations.SingleAsync(o => o.SpaceId == setup.Space && o.Id == id));
        Assert.Equal(40m, historical.Amount);
        Assert.Equal("Despesa inicial", historical.Description);
    }

    [PostgreSqlFact]
    public async Task FailureOnTheSecondTransferLegRollsBackStatusMovementsAndReceipt()
    {
        using var app = await CreateAppAsync();
        var setup = await SetupAsync(app);
        var target = await NewAccountAsync(app, setup.Actor, setup.Space, "Conta de destino", 0m);
        var entry = new CashEntry(CashOperationKind.Transfer, setup.Account, target, null, "Transferência atômica", 40m, 0, Day, Day, null);
        var pending = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(), entry,
            CashStatus.Pending, null, false, default));
        var id = pending.ResourceId!.Value;
        var key = Guid.NewGuid();
        await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION cf_test_reject_second_leg() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.componente = 2 THEN
                    RAISE EXCEPTION 'segunda perna rejeitada em teste';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER cf_test_reject_second_leg BEFORE INSERT ON movimento_caixa
            FOR EACH ROW EXECUTE FUNCTION cf_test_reject_second_leg();
            """));
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => RunAsync(app, motor => motor.ConfirmAsync(setup.Actor,
                setup.Space, id, key, 0, 40m, Day, default)));
            await app.WithDatabaseAsync(async db =>
            {
                Assert.Equal(CashStatus.Pending, await db.CashOperations.Where(o => o.SpaceId == setup.Space && o.Id == id)
                    .Select(o => o.Status).SingleAsync());
                Assert.False(await db.CashMovements.AnyAsync(m => m.SpaceId == setup.Space && m.OperationId == id));
                Assert.False(await db.CashCommands.AnyAsync(c => c.SpaceId == setup.Space && c.Key == key));
                Assert.False(await db.CashRevisions.AnyAsync(c => c.SpaceId == setup.Space && c.OperationId == id));
                return true;
            });
        }
        finally
        {
            await app.WithDatabaseAsync(db => db.Database.ExecuteSqlRawAsync(
                "DROP TRIGGER cf_test_reject_second_leg ON movimento_caixa; DROP FUNCTION cf_test_reject_second_leg();"));
        }
        var retry = await RunAsync(app, motor => motor.ConfirmAsync(setup.Actor, setup.Space, id, key, 0, 40m, Day, default));
        Assert.Equal(CatalogOutcome.Success, retry.Outcome);
        Assert.Equal(60m, await BalanceAsync(app, setup.Space, setup.Account));
        Assert.Equal(40m, await BalanceAsync(app, setup.Space, target));
    }

    [PostgreSqlFact]
    public async Task AccountFilterSortsAndPaginatesWithoutChangingThePendingBalance()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var setup = await SetupAsync(app, browser);
        var other = await NewAccountAsync(app, setup.Actor, setup.Space, "Outra carteira", 0m);
        var category = await CategoryAsync(app, setup.Space, CategoryKind.Expense);
        for (var number = 1; number <= 17; number++)
        {
            var entry = new CashEntry(CashOperationKind.Expense, setup.Account, null, category, $"Parcela {number:00}",
                number, 0, Day, Day, null);
            var result = await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space, Guid.NewGuid(), entry,
                CashStatus.Pending, null, false, default));
            Assert.Equal(CatalogOutcome.Success, result.Outcome);
        }
        var outside = new CashEntry(CashOperationKind.Expense, other, null, category, "Registro de outra conta", 500m, 0, Day, Day, null);
        Assert.Equal(CatalogOutcome.Success, (await RunAsync(app, motor => motor.CreateAsync(setup.Actor, setup.Space,
            Guid.NewGuid(), outside, CashStatus.Pending, null, false, default))).Outcome);

        var path = $"/espacos/{setup.Space}/movimentacoes?conta={setup.Account}&ordem=2";
        using var pageOne = await browser.GetAsync(path);
        var first = await TestApplication.HtmlAsync(pageOne);
        Assert.Contains("Parcela 17", first);
        Assert.DoesNotContain("Parcela 01", first);
        Assert.DoesNotContain("Registro de outra conta", first);
        using var pageTwo = await browser.GetAsync(path + "&pagina=2");
        var second = await TestApplication.HtmlAsync(pageTwo);
        Assert.Contains("Parcela 01", second);
        Assert.DoesNotContain("Parcela 17", second);
        Assert.Equal(100m, await BalanceAsync(app, setup.Space, setup.Account));
    }

    [PostgreSqlFact]
    public async Task SpaceMembershipAndCompositeReferencesProtectReadsAndWrites()
    {
        using var app = await CreateAppAsync();
        using var first = app.NewBrowser();
        using var outsider = app.NewBrowser();
        var owner = await SetupAsync(app, first);
        var other = await SetupAsync(app, outsider);
        var expense = await CategoryAsync(app, owner.Space, CategoryKind.Expense);
        var entry = new CashEntry(CashOperationKind.Expense, owner.Account, null, expense, "Registro isolado", 11m, 0, Day, null, null);
        var created = await RunAsync(app, motor => motor.CreateAsync(owner.Actor, owner.Space, Guid.NewGuid(),
            entry, CashStatus.Realized, Day, false, default));
        Assert.Equal(CatalogOutcome.Success, created.Outcome);
        var foreign = await RunAsync(app, motor => motor.CreateAsync(other.Actor, owner.Space, Guid.NewGuid(),
            entry, CashStatus.Realized, Day, false, default));
        Assert.Equal(CatalogOutcome.Missing, foreign.Outcome);
        var mixed = await RunAsync(app, motor => motor.CreateAsync(owner.Actor, owner.Space, Guid.NewGuid(),
            entry with { AccountId = other.Account }, CashStatus.Realized, Day, false, default));
        Assert.Equal(CatalogOutcome.Invalid, mixed.Outcome);
        using var forbiddenRead = await outsider.GetAsync($"/espacos/{owner.Space}/movimentacoes/{created.ResourceId}");
        Assert.Equal(HttpStatusCode.NotFound, forbiddenRead.StatusCode);
        using var tamperedRead = await outsider.GetAsync($"/espacos/{other.Space}/movimentacoes/{created.ResourceId}");
        Assert.Equal(HttpStatusCode.NotFound, tamperedRead.StatusCode);
        using var noCsrf = await first.PostAsync($"/espacos/{owner.Space}/movimentacoes/nova", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
    }

    private async Task<TestApplication> CreateAppAsync()
    {
        var app = new TestApplication(database.ConnectionString);
        try
        {
            await app.WithDatabaseAsync(async db => { await db.Database.MigrateAsync(); return true; });
            return app;
        }
        catch { app.Dispose(); throw; }
    }

    private static async Task<(Guid Actor, Guid Space, Guid Account)> SetupAsync(TestApplication app, HttpClient? authenticatedBrowser = null)
    {
        using var internalBrowser = authenticatedBrowser is null ? app.NewBrowser() : null;
        var browser = authenticatedBrowser ?? internalBrowser!;
        var address = TestApplication.NewAddress();
        var actor = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var space = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == actor).Select(s => s.Id).SingleAsync());
        return (actor, space, await NewAccountAsync(app, actor, space, "Conta de origem", 100m));
    }

    private static async Task<Guid> NewAccountAsync(TestApplication app, Guid user, Guid space, string name, decimal amount)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<AccountCatalog>().CreateAsync(user, space,
            new AccountProfile(name, AccountKind.Checking, null, FinanceColor.Green, FinanceIcon.Wallet),
            amount, Day.AddDays(-1), Guid.NewGuid(), default);
        Assert.Equal(CatalogOutcome.Success, result.Outcome);
        return result.ResourceId!.Value;
    }

    private static async Task<CatalogResult> RunAsync(TestApplication app, Func<MovementEngine, Task<CatalogResult>> action)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<MovementEngine>());
    }

    private static Task<Guid> CategoryAsync(TestApplication app, Guid space, CategoryKind kind) =>
        app.WithDatabaseAsync(db => db.Categories.Where(c => c.SpaceId == space && c.Kind == kind).OrderBy(c => c.Name)
            .Select(c => c.Id).FirstAsync());

    private static Task<decimal> BalanceAsync(TestApplication app, Guid space, Guid account) =>
        app.WithDatabaseAsync(db => db.CashMovements.Where(m => m.SpaceId == space && m.AccountId == account).SumAsync(m => m.Amount));

    private static (string, string)[] Fields(Guid account, Guid category, string description, string amount, Guid key) =>
    [
        ("Form.Kind", "4"), ("Form.Status", "1"), ("Form.Description", description), ("Form.Amount", amount),
        ("Form.AccountId", account.ToString()), ("Form.CategoryId", category.ToString()),
        ("Form.Competence", Day.ToString("yyyy-MM-dd")), ("Form.DueDate", Day.ToString("yyyy-MM-dd")),
        ("Form.RequestKey", key.ToString()), ("Form.Version", "0")
    ];
}
