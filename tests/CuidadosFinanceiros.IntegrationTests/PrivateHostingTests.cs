using System.Net;
using CuidadosFinanceiros.Infrastructure.Identity;
using CuidadosFinanceiros.Web.Setup;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class PrivateHostingTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void PublishedHostRequiresAnOwner(string? value) =>
        Assert.Throws<InvalidOperationException>(() => PrivateAccess.FromConfiguration(value, true));

    [PostgreSqlFact]
    public async Task OnlyOwnerCanSignInAndOldCookiesAreRejected()
    {
        var id = Guid.NewGuid();
        var owner = TestApplication.NewAddress();
        var other = TestApplication.NewAddress();
        using var app = new TestApplication(database.ConnectionString);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var db = services.GetRequiredService<Infrastructure.Persistence.ApplicationDbContext>();
            await db.Database.MigrateAsync();
            var activation = services.GetRequiredService<AccountActivation>();
            Assert.True(await activation.ProvisionOwnerAsync(id, owner, TestApplication.Password, default));
            Assert.False(await activation.ProvisionOwnerAsync(Guid.NewGuid(), other, TestApplication.Password, default));
            Assert.Single(await db.FinancialSpaces.Where(s => s.PersonalOwnerId == id).ToListAsync());
        }
        using var visitor = app.NewBrowser();
        await app.ActivateAsync(visitor, other);
        using var login = await TestApplication.LoginAsync(visitor, other);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("__Host-CuidadosFinanceiros.Sessao=")).Split(';')[0];
        using var restricted = app.WithWebHostBuilder(builder => builder.UseSetting("PrivateAccess:OwnerId", id.ToString()));
        HttpClient Browser() => restricted.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });
        using var old = Browser();
        old.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Forbidden, (await old.GetAsync("/espacos")).StatusCode);
        using var browser = Browser();
        var page = await browser.GetStringAsync("/conta/entrar");
        Assert.DoesNotContain("recuperar-senha", page);
        Assert.DoesNotContain("demonstracao", page);
        foreach (var path in new[] { "/conta/cadastro", "/conta/confirmar", "/conta/reenviar-confirmacao",
                     "/conta/recuperar-senha", "/conta/redefinir-senha", "/convites/aceitar", "/demonstracao" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync(path)).StatusCode);
            if (path != "/demonstracao")
                Assert.Equal(HttpStatusCode.NotFound, (await browser.PostAsync(path, null)).StatusCode);
        }
        using var denied = await TestApplication.LoginAsync(browser, other);
        Assert.Contains("Não foi possível entrar", await TestApplication.HtmlAsync(denied));
        Assert.Equal(HttpStatusCode.Redirect, (await browser.GetAsync("/espacos")).StatusCode);
        using var accepted = await TestApplication.LoginAsync(browser, owner);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/espacos")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await browser.PostAsync($"/espacos/{Guid.NewGuid()}/configuracoes/convites", null)).StatusCode);
    }
}
