using System.Net;
using CuidadosFinanceiros.Domain.Finance;
using CuidadosFinanceiros.Domain.Spaces;
using CuidadosFinanceiros.Web.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class FinancialCatalogTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const string OpeningDate = "2026-01-10";
    private const string AdjustmentDate = "2026-01-12";

    [PostgreSqlFact]
    public async Task AccountBalanceIsDerivedAndRetriesKeepOneOpeningAndOneAdjustment()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var space = await PersonalSpaceAsync(app, browser);
        var path = $"/espacos/{space}/contas";

        using var empty = await browser.GetAsync(path);
        Assert.Contains("Nenhuma conta cadastrada", await TestApplication.HtmlAsync(empty));
        var key = Guid.NewGuid();
        var fields = OpenFields("Conta doméstica", "100,00", key);
        using var created = await TestApplication.SubmitAsync(browser, path + "/nova", fields);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var detail = created.Headers.Location!.OriginalString;
        var accountId = Guid.Parse(detail.Split('/').Last());
        using var openingReplay = await TestApplication.SubmitAsync(browser, path + "/nova", fields);
        Assert.Equal(detail, openingReplay.Headers.Location?.OriginalString);
        using var conflict = await TestApplication.SubmitAsync(browser, path + "/nova", OpenFields("Conta doméstica", "200,00", key));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var duplicate = await TestApplication.SubmitAsync(browser, path + "/nova", OpenFields("CONTA   DOMÉSTICA", "0,00", Guid.NewGuid()));
        Assert.Contains("Já existe uma conta com esse nome", await TestApplication.HtmlAsync(duplicate));
        using var fractionalCent = await TestApplication.SubmitAsync(browser, path + "/nova", OpenFields("Inválida", "5,001", Guid.NewGuid()));
        Assert.Contains("até duas casas decimais", await TestApplication.HtmlAsync(fractionalCent));
        using var zero = await TestApplication.SubmitAsync(browser, path + "/nova", OpenFields("Carteira zerada", "0,00", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Redirect, zero.StatusCode);

        using var edited = await TestApplication.SubmitAsync(browser, detail + "/editar",
            ("Form.Name", "Conta de casa"), ("Form.Kind", "2"), ("Form.Institution", "Instituição teste"),
            ("Form.Color", "2"), ("Form.Icon", "3"), ("Form.OpeningBalance", "999,99"));
        Assert.Equal(HttpStatusCode.Redirect, edited.StatusCode);

        var csrf = await TestApplication.AntiforgeryAsync(browser, detail + "/ajuste");
        var change = AdjustmentFields("-24,50", "Conferência em cartão", Guid.NewGuid());
        var replays = await Task.WhenAll(
            TestApplication.PostAsync(browser, detail + "/ajuste", csrf, change),
            TestApplication.PostAsync(browser, detail + "/ajuste", csrf, change));
        foreach (var replay in replays)
        {
            using (replay)
                Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
        }

        using var ledger = await browser.GetAsync(detail);
        var html = await TestApplication.HtmlAsync(ledger);
        Assert.Contains("Conta de casa", html);
        Assert.Contains("Conta poupança", html);
        Assert.Contains("100,00", html);
        Assert.Contains("75,50", html);
        Assert.Contains("Conferência em cartão", html);
        Assert.DoesNotContain("999,99", html);
        using var listing = await browser.GetAsync(path);
        Assert.Contains("75,50", await TestApplication.HtmlAsync(listing));

        using var tooEarly = await TestApplication.SubmitAsync(browser, detail + "/ajuste",
            AdjustmentFields("1,00", "Antes de abrir", Guid.NewGuid(), "2026-01-09"));
        Assert.Contains("entre a abertura da conta e hoje", await TestApplication.HtmlAsync(tooEarly));
        using var nonzero = await TestApplication.SubmitAsync(browser, detail + "/arquivar");
        Assert.Contains("Zere o saldo da conta", await TestApplication.HtmlAsync(nonzero));
        using var settle = await TestApplication.SubmitAsync(browser, detail + "/ajuste",
            AdjustmentFields("-75,50", "Encerramento conferido", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Redirect, settle.StatusCode);
        using var archived = await TestApplication.SubmitAsync(browser, detail + "/arquivar");
        Assert.Equal(HttpStatusCode.Redirect, archived.StatusCode);
        using var final = await browser.GetAsync(detail);
        var archivedHtml = await TestApplication.HtmlAsync(final);
        Assert.Contains("Arquivada", archivedHtml);
        Assert.Contains("Abertura de conta", archivedHtml);
        Assert.Contains("Encerramento conferido", archivedHtml);
        Assert.DoesNotContain("Registrar ajuste</a>", archivedHtml);

        var counts = await app.WithDatabaseAsync(async db => (
            Operations: await db.CashOperations.CountAsync(o => o.SpaceId == space && o.AccountId == accountId),
            Movements: await db.CashMovements.CountAsync(m => m.SpaceId == space && m.AccountId == accountId),
            ZeroMovements: await db.CashMovements.CountAsync(m => m.SpaceId == space && m.Amount == 0),
            AdjustmentsAudited: await db.SpaceAuditEvents.CountAsync(e => e.SpaceId == space && e.Action == "saldo_ajustado" && e.ResourceId != null)));
        Assert.Equal((3, 3, 0, 2), counts);
    }

    [PostgreSqlFact]
    public async Task CategoriesEnforceHierarchyEssentialityUniquenessAndArchiveOrder()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        using var otherBrowser = app.NewBrowser();
        var space = await PersonalSpaceAsync(app, browser);
        var otherSpace = await PersonalSpaceAsync(app, otherBrowser);
        var path = $"/espacos/{space}/categorias";

        using var initial = await browser.GetAsync(path);
        var initialHtml = await TestApplication.HtmlAsync(initial);
        Assert.Contains("Predefinida", initialHtml);
        Assert.Contains("Salário", initialHtml);
        var foreignParent = await FindCategoryIdAsync(app, otherSpace, "Moradia");

        using var rootResult = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Educação"));
        Assert.Equal(HttpStatusCode.Redirect, rootResult.StatusCode);
        var root = await FindCategoryIdAsync(app, space, "Educação");
        using var childResult = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Cursos", root, essential: "true"));
        Assert.Equal(HttpStatusCode.Redirect, childResult.StatusCode);
        var child = await FindCategoryIdAsync(app, space, "Cursos");
        using var renamed = await TestApplication.SubmitAsync(browser, path + $"/{child}/editar", CategoryFields("Cursos técnicos", root));
        Assert.Equal(HttpStatusCode.Redirect, renamed.StatusCode);

        using var duplicate = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("CURSOS TÉCNICOS", root));
        Assert.Contains("Já existe uma categoria", await TestApplication.HtmlAsync(duplicate));
        using var tooDeep = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Extensão", child));
        Assert.Contains("categoria principal ativa", await TestApplication.HtmlAsync(tooDeep));
        using var crossSpace = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Inconsistente", foreignParent));
        Assert.Contains("categoria principal válida deste espaço", await TestApplication.HtmlAsync(crossSpace));
        using var wrongType = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Receita mista", root, kind: "1"));
        Assert.Contains("do mesmo tipo", await TestApplication.HtmlAsync(wrongType));
        using var essentialIncome = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Receita essencial", kind: "1", essential: "true"));
        Assert.Contains("Essencialidade é uma classificação de despesas", await TestApplication.HtmlAsync(essentialIncome));
        using var reclassify = await TestApplication.SubmitAsync(browser, path + $"/{root}/editar", CategoryFields("Renda", kind: "1"));
        Assert.Contains("deve permanecer no mesmo tipo e nível", await TestApplication.HtmlAsync(reclassify));

        using var parentArchive = await TestApplication.SubmitAsync(browser, path + $"/{root}/arquivar");
        Assert.Contains("Arquive as subcategorias ativas primeiro", await TestApplication.HtmlAsync(parentArchive));
        using var childArchive = await TestApplication.SubmitAsync(browser, path + $"/{child}/arquivar");
        Assert.Equal(HttpStatusCode.Redirect, childArchive.StatusCode);
        using var archive = await TestApplication.SubmitAsync(browser, path + $"/{root}/arquivar");
        Assert.Equal(HttpStatusCode.Redirect, archive.StatusCode);
        using var afterArchive = await browser.GetAsync(path);
        Assert.Contains("Cursos técnicos", await TestApplication.HtmlAsync(afterArchive));
        using var archivedParent = await TestApplication.SubmitAsync(browser, path + "/nova", CategoryFields("Ainda não", root));
        Assert.Contains("categoria principal ativa", await TestApplication.HtmlAsync(archivedParent));

        var history = await app.WithDatabaseAsync(db => db.Categories.SingleAsync(category => category.SpaceId == space && category.Id == child));
        Assert.Equal(root, history.ParentId);
        Assert.NotNull(history.ArchivedAt);
    }

    [PostgreSqlFact]
    public async Task CatalogRoutesRejectIdsFromOtherSpacesAndWritesFromReaders()
    {
        using var app = await CreateAppAsync();
        using var owner = app.NewBrowser();
        using var reader = app.NewBrowser();
        var ownerSpace = await PersonalSpaceAsync(app, owner);
        var readerSpace = await PersonalSpaceAsync(app, reader);
        var family = await app.WithDatabaseAsync(async db =>
        {
            var ownerSpaceRow = await db.FinancialSpaces.SingleAsync(space => space.Id == ownerSpace);
            var readerSpaceRow = await db.FinancialSpaces.SingleAsync(space => space.Id == readerSpace);
            var now = DateTimeOffset.UtcNow;
            var shared = FinancialSpace.CreateFamily("Casa da família", now);
            db.FinancialSpaces.Add(shared);
            db.Memberships.AddRange(SpaceMembership.Create(shared, ownerSpaceRow.PersonalOwnerId!.Value, SpaceRole.Owner, now),
                SpaceMembership.Create(shared, readerSpaceRow.PersonalOwnerId!.Value, SpaceRole.Reader, now));
            await db.SaveChangesAsync();
            return shared.Id;
        });

        using var created = await TestApplication.SubmitAsync(owner, $"/espacos/{ownerSpace}/contas/nova",
            OpenFields("Valor particular", "200,00", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var privateRoute = created.Headers.Location!.OriginalString;
        var accountId = Guid.Parse(privateRoute.Split('/').Last());
        using var direct = await reader.GetAsync(privateRoute);
        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
        var ownedPath = $"/espacos/{readerSpace}/contas";
        using var tampered = await reader.GetAsync(ownedPath + $"/{accountId}");
        Assert.Equal(HttpStatusCode.NotFound, tampered.StatusCode);
        var csrf = await TestApplication.AntiforgeryAsync(reader, ownedPath);
        using var crossEdit = await TestApplication.PostAsync(reader, ownedPath + $"/{accountId}/editar", csrf,
            ("Form.Name", "Nome indevido"), ("Form.Kind", "1"), ("Form.Color", "1"), ("Form.Icon", "1"));
        Assert.Equal(HttpStatusCode.NotFound, crossEdit.StatusCode);

        using var noCsrf = await owner.PostAsync($"/espacos/{ownerSpace}/contas/nova", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var familyView = await reader.GetAsync($"/espacos/{family}/contas");
        Assert.Contains("Nenhuma conta cadastrada", await TestApplication.HtmlAsync(familyView));
        using var readerCreate = await TestApplication.PostAsync(reader, $"/espacos/{family}/contas/nova", csrf,
            OpenFields("Leitor não pode gravar", "0,00", Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.Forbidden, readerCreate.StatusCode);
        using var readerCategory = await TestApplication.PostAsync(reader, $"/espacos/{family}/categorias/nova", csrf, CategoryFields("Sem acesso"));
        Assert.Equal(HttpStatusCode.Forbidden, readerCategory.StatusCode);
    }

    [Theory]
    [InlineData("1.234,56", "1234.56", true)]
    [InlineData("−12,30", "-12.30", true)]
    [InlineData("5,012", "0", false)]
    [InlineData("0.001", "0", false)]
    [InlineData("8.50", "0", false)]
    public void MoneyInputUsesBrazilianNotationAndDoesNotRoundFractionsOfCents(string input, string expected, bool valid)
    {
        Assert.Equal(valid, FinanceUi.TryMoney(input, out var amount));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), amount);
    }

    private async Task<TestApplication> CreateAppAsync()
    {
        var app = new TestApplication(database.ConnectionString);
        try
        {
            await app.WithDatabaseAsync(async db =>
            {
                await db.Database.MigrateAsync();
                return true;
            });
            return app;
        }
        catch
        {
            app.Dispose();
            throw;
        }
    }

    private static async Task<Guid> PersonalSpaceAsync(TestApplication app, HttpClient browser)
    {
        var address = TestApplication.NewAddress();
        var user = await app.ActivateAsync(browser, address);
        using var login = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        return await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(space => space.PersonalOwnerId == user)
            .Select(space => space.Id).SingleAsync());
    }

    private static Task<Guid> FindCategoryIdAsync(TestApplication app, Guid space, string name) =>
        app.WithDatabaseAsync(db => db.Categories.Where(category => category.SpaceId == space && category.Name == name)
            .Select(category => category.Id).SingleAsync());

    private static (string, string)[] OpenFields(string name, string amount, Guid key) =>
    [
        ("Form.Name", name), ("Form.Kind", "1"), ("Form.Color", "1"), ("Form.Icon", "1"),
        ("Form.OpeningBalance", amount), ("Form.OpeningDate", OpeningDate), ("Form.RequestKey", key.ToString())
    ];

    private static (string, string)[] AdjustmentFields(string amount, string reason, Guid key, string date = AdjustmentDate) =>
    [
        ("Form.Difference", amount), ("Form.Reason", reason), ("Form.Date", date), ("Form.RequestKey", key.ToString())
    ];

    private static (string, string)[] CategoryFields(string name, Guid? parent = null, string kind = "2", string essential = "") =>
    [
        ("Form.Name", name), ("Form.Kind", kind), ("Form.ParentId", parent?.ToString() ?? ""),
        ("Form.Color", "2"), ("Form.Icon", "4"), ("Form.IsEssential", essential)
    ];
}
