using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class ReadinessTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    [PostgreSqlFact]
    public async Task ProbesAreAnonymousAndDoNotApplyMigrations()
    {
        using var app = new TestApplication(database.ConnectionString);
        using var browser = app.NewBrowser();
        Assert.Equal("OK", await browser.GetStringAsync("/health/live"));
        using var pending = await browser.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, pending.StatusCode);
        Assert.Equal("Indisponível", await pending.Content.ReadAsStringAsync());
        await app.WithDatabaseAsync(async db =>
        {
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            await db.Database.MigrateAsync();
            return true;
        });
        using var ready = await browser.GetAsync("/health/ready");
        Assert.Equal("OK", await TestApplication.HtmlAsync(ready));
        Assert.True(ready.Headers.CacheControl?.NoStore);
        Assert.Equal("DENY", ready.Headers.GetValues("X-Frame-Options").Single());
    }
}
