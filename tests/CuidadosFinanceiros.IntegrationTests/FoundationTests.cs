using System.Net;
using CuidadosFinanceiros.Domain.Spaces;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class FoundationTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgreSqlFact]
    public async Task RegistrationRequiresConfirmationAndConcurrentConfirmationCreatesOnePersonalSpace()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        using var otherBrowser = app.NewBrowser();
        var address = TestApplication.NewAddress();
        var link = await app.RegisterAsync(browser, address);
        var userId = Guid.Parse(TestApplication.ReadLink(link).UserId);

        using var loginBeforeConfirmation = await TestApplication.LoginAsync(browser, address);
        Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(loginBeforeConfirmation));
        var antiforgery = await TestApplication.AntiforgeryAsync(browser, link.PathAndQuery);
        var otherAntiforgery = await TestApplication.AntiforgeryAsync(otherBrowser, link.PathAndQuery);
        var countBeforeConfirmation = await app.WithDatabaseAsync(db => db.FinancialSpaces.CountAsync(s => s.PersonalOwnerId == userId));
        Assert.Equal(0, countBeforeConfirmation);

        var distinctAttempts = await Task.WhenAll(TestApplication.ConfirmAsync(browser, link, antiforgery),
            TestApplication.ConfirmAsync(otherBrowser, link, otherAntiforgery));
        foreach (var attempt in distinctAttempts)
        {
            using (attempt)
                Assert.Contains("Conta confirmada", await TestApplication.HtmlAsync(attempt));
        }

        var membership = await app.WithDatabaseAsync(async db =>
        {
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            var space = await db.FinancialSpaces.SingleAsync(s => s.PersonalOwnerId == userId);
            Assert.Single(await db.SpaceAuditEvents.Where(a => a.SpaceId == space.Id).ToListAsync());
            Assert.Single(await db.Memberships.Where(m => m.SpaceId == space.Id).ToListAsync());
            return await db.Memberships.SingleAsync(m => m.SpaceId == space.Id && m.UserId == userId);
        });
        Assert.Equal(SpaceRole.Owner, membership.Role);
        Assert.True(membership.IsActive);
        await Assert.ThrowsAsync<DbUpdateException>(() => app.WithDatabaseAsync(db =>
        {
            db.FinancialSpaces.Add(FinancialSpace.CreatePersonal(userId, DateTimeOffset.UtcNow));
            return db.SaveChangesAsync();
        }));

        using var login = await TestApplication.LoginAsync(browser, address, returnUrl: "https://example.test/externo");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        Assert.Equal("/espacos", login.Headers.Location?.OriginalString);
        Assert.Contains(login.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.Contains("__Host-CuidadosFinanceiros.Sessao=") && cookie.Contains("httponly") && cookie.Contains("secure"));
    }

    [PostgreSqlFact]
    public async Task PrivateSpaceAccessAndChangesRequireTheRightMembershipAndCsrf()
    {
        using var app = await CreateAppAsync();
        using var ownerBrowser = app.NewBrowser();
        using var outsiderBrowser = app.NewBrowser();
        var owner = TestApplication.NewAddress();
        var outsider = TestApplication.NewAddress();
        var ownerId = await app.ActivateAsync(ownerBrowser, owner);
        var outsiderId = await app.ActivateAsync(outsiderBrowser, outsider);
        using var ownerLogin = await TestApplication.LoginAsync(ownerBrowser, owner);
        using var outsiderLogin = await TestApplication.LoginAsync(outsiderBrowser, outsider);
        Assert.Equal(HttpStatusCode.Redirect, ownerLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, outsiderLogin.StatusCode);

        var spaceId = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == ownerId)
            .Select(s => s.Id).SingleAsync());
        var outsiderSpaceId = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(s => s.PersonalOwnerId == outsiderId)
            .Select(s => s.Id).SingleAsync());
        var route = $"/espacos/{spaceId}";
        using var foreignPage = await outsiderBrowser.GetAsync(route);
        Assert.Equal(HttpStatusCode.NotFound, foreignPage.StatusCode);
        using var outsiderList = await outsiderBrowser.GetAsync("/espacos");
        Assert.DoesNotContain(spaceId.ToString(), await TestApplication.HtmlAsync(outsiderList));

        var outsiderToken = await TestApplication.AntiforgeryAsync(outsiderBrowser, "/espacos");
        using var foreignPost = await TestApplication.PostAsync(outsiderBrowser, route + "/nome", outsiderToken,
            ("Rename.Name", "Mudança alheia"), ("spaceId", outsiderSpaceId.ToString()));
        Assert.Equal(HttpStatusCode.NotFound, foreignPost.StatusCode);
        using var noToken = await ownerBrowser.PostAsync(route + "/nome",
            new FormUrlEncodedContent([KeyValuePair.Create("Rename.Name", "Sem token")]));
        Assert.Equal(HttpStatusCode.BadRequest, noToken.StatusCode);

        var ownerToken = await TestApplication.AntiforgeryAsync(ownerBrowser, route);
        using var rename = await TestApplication.PostAsync(ownerBrowser, route + "/nome", ownerToken, ("Rename.Name", "Minha reserva"));
        Assert.Equal(HttpStatusCode.Redirect, rename.StatusCode);
        var audited = await app.WithDatabaseAsync(db => db.SpaceAuditEvents
            .CountAsync(a => a.SpaceId == spaceId && a.Action == "espaco_renomeado"));
        Assert.Equal(1, audited);
        using var updated = await ownerBrowser.GetAsync(route);
        Assert.Contains("Minha reserva", await TestApplication.HtmlAsync(updated));

        using var logoutWithoutToken = await ownerBrowser.PostAsync("/conta/sair", new FormUrlEncodedContent([]));
        Assert.Equal(HttpStatusCode.BadRequest, logoutWithoutToken.StatusCode);
        using var getLogout = await ownerBrowser.GetAsync("/conta/sair");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, getLogout.StatusCode);
        using var logout = await TestApplication.PostAsync(ownerBrowser, "/conta/sair", ownerToken);
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        using var afterLogout = await ownerBrowser.GetAsync(route);
        Assert.Equal(HttpStatusCode.Redirect, afterLogout.StatusCode);
        Assert.StartsWith("https://localhost/conta/entrar", afterLogout.Headers.Location?.OriginalString);
    }

    [PostgreSqlFact]
    public async Task RecoveryChangesPasswordAndRejectsReuse()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var address = TestApplication.NewAddress();
        var unknown = TestApplication.NewAddress();
        await app.ActivateAsync(browser, address);

        using var missing = await TestApplication.SubmitAsync(browser, "/conta/recuperar-senha", ("Email", unknown));
        using var requested = await TestApplication.SubmitAsync(browser, "/conta/recuperar-senha", ("Email", address));
        Assert.Contains("Se existir uma conta confirmada", await TestApplication.HtmlAsync(missing));
        Assert.Contains("Se existir uma conta confirmada", await TestApplication.HtmlAsync(requested));
        Assert.Equal(0, app.Email.CountFor(unknown));
        var link = app.Email.GetLink(address, "Redefina sua senha");
        var (userId, code) = TestApplication.ReadLink(link);
        var antiforgery = await TestApplication.AntiforgeryAsync(browser, link.PathAndQuery);
        const string newPassword = "outra senha longa 456";

        using var reset = await TestApplication.PostAsync(browser, "/conta/redefinir-senha", antiforgery,
            ("UserId", userId), ("Code", code), ("Password", newPassword), ("ConfirmPassword", newPassword));
        Assert.Contains("Senha redefinida", await TestApplication.HtmlAsync(reset));
        Assert.True(reset.Headers.CacheControl?.NoStore);

        using var reuse = await TestApplication.PostAsync(browser, "/conta/redefinir-senha", antiforgery,
            ("UserId", userId), ("Code", code), ("Password", newPassword), ("ConfirmPassword", newPassword));
        Assert.Contains("Link inválido ou expirado", await TestApplication.HtmlAsync(reuse));
        using var oldLogin = await TestApplication.LoginAsync(browser, address);
        Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(oldLogin));
        using var newLogin = await TestApplication.LoginAsync(browser, address, newPassword);
        Assert.Equal(HttpStatusCode.Redirect, newLogin.StatusCode);
    }

    [PostgreSqlFact]
    public async Task ReaderCannotWriteAndRevocationTakesEffectWithinTheExistingSession()
    {
        using var app = await CreateAppAsync();
        using var ownerBrowser = app.NewBrowser();
        using var readerBrowser = app.NewBrowser();
        var ownerId = await app.ActivateAsync(ownerBrowser, TestApplication.NewAddress());
        var address = TestApplication.NewAddress();
        var readerId = await app.ActivateAsync(readerBrowser, address);
        var spaceId = await app.WithDatabaseAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var space = FinancialSpace.CreateFamily("Família teste", now);
            db.FinancialSpaces.Add(space);
            db.Memberships.AddRange(SpaceMembership.Create(space, ownerId, SpaceRole.Owner, now),
                SpaceMembership.Create(space, readerId, SpaceRole.Reader, now));
            await db.SaveChangesAsync();
            return space.Id;
        });

        using var login = await TestApplication.LoginAsync(readerBrowser, address);
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var route = $"/espacos/{spaceId}";
        using var page = await readerBrowser.GetAsync(route);
        Assert.Contains("Família teste", await TestApplication.HtmlAsync(page));
        var csrf = await TestApplication.AntiforgeryAsync(readerBrowser, route);
        using var write = await TestApplication.PostAsync(readerBrowser, route + "/nome", csrf, ("Rename.Name", "Invasão"));
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);

        await app.WithDatabaseAsync(async db =>
        {
            var member = await db.Memberships.SingleAsync(m => m.SpaceId == spaceId && m.UserId == readerId);
            member.Revoke(DateTimeOffset.UtcNow);
            return await db.SaveChangesAsync();
        });
        using var revokedPage = await readerBrowser.GetAsync(route);
        Assert.Equal(HttpStatusCode.NotFound, revokedPage.StatusCode);
        using var revokedPost = await TestApplication.PostAsync(readerBrowser, route + "/nome", csrf, ("Rename.Name", "Invasão"));
        Assert.Equal(HttpStatusCode.NotFound, revokedPost.StatusCode);
    }

    [PostgreSqlFact]
    public async Task PublicDemoAndPrivateSectionsUseSeparateRoutesAndContent()
    {
        using var app = await CreateAppAsync();
        using var visitor = app.NewBrowser();
        using var owner = app.NewBrowser();
        var address = TestApplication.NewAddress();
        var userId = await app.ActivateAsync(owner, address);
        var spaceId = await app.WithDatabaseAsync(db => db.FinancialSpaces.Where(space => space.PersonalOwnerId == userId)
            .Select(space => space.Id).SingleAsync());

        using var demo = await visitor.GetAsync("/demonstracao/movimentacoes");
        var demoHtml = await TestApplication.HtmlAsync(demo);
        Assert.Contains("Supermercado Vila", demoHtml);
        Assert.DoesNotContain(spaceId.ToString(), demoHtml);

        var privateRoute = $"/espacos/{spaceId}/interface/movimentacoes";
        using var noSession = await visitor.GetAsync(privateRoute);
        Assert.Equal(HttpStatusCode.Redirect, noSession.StatusCode);
        using var session = await TestApplication.LoginAsync(owner, address);
        Assert.Equal(HttpStatusCode.Redirect, session.StatusCode);
        using var alias = await owner.GetAsync(privateRoute);
        Assert.Equal(HttpStatusCode.Redirect, alias.StatusCode);
        using var privatePage = await owner.GetAsync(alias.Headers.Location);
        var privateHtml = await TestApplication.HtmlAsync(privatePage);
        Assert.Contains("Nenhuma movimentação encontrada", privateHtml);
        Assert.DoesNotContain("Supermercado Vila", privateHtml);
    }

    [PostgreSqlFact]
    public async Task DevelopmentDeliveryWritesAnEmailToThePickupDirectory()
    {
        var pickup = Directory.CreateTempSubdirectory("cuidados-email-");
        try
        {
            using var app = await CreateAppAsync(pickup.FullName);
            using var browser = app.NewBrowser();
            var address = TestApplication.NewAddress();
            using var response = await TestApplication.SubmitAsync(browser, "/conta/cadastro",
                ("Email", address), ("Password", TestApplication.Password), ("ConfirmPassword", TestApplication.Password));
            Assert.Contains("Confirmação de cadastro", await TestApplication.HtmlAsync(response));
            var file = Assert.Single(pickup.EnumerateFiles("*.eml"));
            Assert.Contains($"To: {address}", await File.ReadAllTextAsync(file.FullName));
        }
        finally
        {
            foreach (var file in pickup.EnumerateFiles("*.eml"))
                file.Delete();
            pickup.Delete();
        }
    }

    [PostgreSqlFact]
    public async Task UnexpectedErrorReturnsAReferenceWithoutPrivateDetails()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var address = TestApplication.NewAddress();
        app.Email.SendFailure = new InvalidOperationException("segredo-ficticio-de-teste");

        using var response = await TestApplication.SubmitAsync(browser, "/conta/cadastro",
            ("Email", address), ("Password", TestApplication.Password), ("ConfirmPassword", TestApplication.Password));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Referência", body);
        Assert.DoesNotContain("segredo-ficticio-de-teste", body);
        Assert.DoesNotContain(address, body);
    }

    [PostgreSqlFact]
    public async Task AuthenticationIssuesProtectedCookiesAndLimitsRepeatedFailures()
    {
        using var app = await CreateAppAsync();
        using var browser = app.NewBrowser();
        var address = TestApplication.NewAddress();
        var user = await app.ActivateAsync(browser, address);

        using var valid = await TestApplication.LoginAsync(browser, address);
        Assert.Equal(HttpStatusCode.Redirect, valid.StatusCode);
        var session = Assert.Single(valid.Headers.GetValues("Set-Cookie"), value =>
            value.StartsWith("__Host-CuidadosFinanceiros.Sessao=", StringComparison.Ordinal));
        Assert.Contains("secure", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", session, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", session, StringComparison.OrdinalIgnoreCase);

        using var failedBrowser = app.NewBrowser();
        var csrf = await TestApplication.AntiforgeryAsync(failedBrowser, "/conta/entrar");
        Task<HttpResponseMessage> Attempt(string password) => TestApplication.PostAsync(failedBrowser, "/conta/entrar", csrf,
            ("Email", address), ("Password", password));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failure = await Attempt("senha fictícia incorreta");
            Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(failure));
        }
        using var locked = await Attempt(TestApplication.Password);
        Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(locked));
        Assert.True(await app.WithDatabaseAsync(db => db.Users.AnyAsync(u => u.Id == user && u.LockoutEnd > DateTimeOffset.UtcNow)));

        var throttled = false;
        for (var attempt = 0; attempt <= 20 && !throttled; attempt++)
        {
            using var repeated = await Attempt(TestApplication.Password);
            throttled = repeated.StatusCode == HttpStatusCode.TooManyRequests;
        }
        Assert.True(throttled);
    }

    private async Task<TestApplication> CreateAppAsync(string? pickupDirectory = null)
    {
        var app = new TestApplication(database.ConnectionString, pickupDirectory);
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
}
