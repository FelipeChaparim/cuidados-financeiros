using CuidadosFinanceiros.Web.Setup;
using Npgsql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class DeploymentTests
{
    private static string SecureConnection(string value) => PostgresConnection.Resolve(
        new ConfigurationManager { ["ConnectionStrings:PostgreSql"] = value }, published: true);

    [Fact]
    public async Task RenderUsesTheAssignedHostAndPortAndRejectsPlainHttp()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var app = factory.WithWebHostBuilder(host => host
            .UseEnvironment("Production")
            .UseSetting("RENDER", "true")
            .UseSetting("PORT", "10001")
            .UseSetting("RENDER_EXTERNAL_HOSTNAME", "example.onrender.com")
            .UseSetting("PrivateAccess:OwnerId", Guid.NewGuid().ToString())
            .UseSetting("DataProtection:KeyRingPath", Path.Combine(Path.GetTempPath(), "cf-render-tests", Guid.NewGuid().ToString("N")))
            .UseSetting("ConnectionStrings:DefaultConnection", "Host=localhost;Database=unused;SSL Mode=VerifyFull"));
        using var browser = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://example.onrender.com"), AllowAutoRedirect = false
        });
        Assert.Equal("http://0.0.0.0:10001", app.Services.GetRequiredService<IConfiguration>()["urls"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync("/")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/health/live")).StatusCode);
        browser.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        using var page = await browser.GetAsync("/conta/entrar");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.True(page.Headers.Contains("Strict-Transport-Security"));
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/conta/cadastro")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync("http://other.onrender.com/")).StatusCode);
    }

    [Theory]
    [InlineData("postgresql", "ep-test-pooler.eu.aws.neon.tech")]
    [InlineData("postgres", "ep-test.eu.aws.neon.tech")]
    public void NeonUrlPreservesCredentialsAndEnforcesVerifiedTls(string scheme, string host)
    {
        var config = new ConfigurationManager
        {
            ["ConnectionStrings:PostgreSql"] = "Host=old;Database=old",
            ["ConnectionStrings:DefaultConnection"] =
                $"{scheme}://user%40test:abc%3B%3D%23%3A%2F+%252F@{host}:5433/db%20name?sslmode=require&channel_binding=require"
        };
        var parsed = new NpgsqlConnectionStringBuilder(PostgresConnection.Resolve(config, published: false));
        Assert.Equal(host, parsed.Host);
        Assert.Equal(5433, parsed.Port);
        Assert.Equal("user@test", parsed.Username);
        Assert.Equal("abc;=#:/+%2F", parsed.Password);
        Assert.Equal("db name", parsed.Database);
        Assert.Equal(ChannelBinding.Require, parsed.ChannelBinding);
        Assert.Equal(SslMode.VerifyFull, parsed.SslMode);
        Assert.Equal(15, parsed.MaxPoolSize);
    }

    [Theory]
    [InlineData("postgresql://u:private-marker@db.neon.tech/db?sslmode=disable")]
    [InlineData("postgresql://u:private-marker@db.neon.tech/db?sslmode=require&sslmode=prefer")]
    [InlineData("postgresql://u:private-marker@db.neon.tech/db?unknown=value")]
    [InlineData("postgresql://u:private-marker@db.neon.tech/")]
    [InlineData("Host=db.neon.tech;Database=db;Password=private-marker;SSL Mode=Disable")]
    [InlineData("Host=db.neon.tech;Database=db;Password=private-marker;SSL Mode=Prefer")]
    public void InvalidSettingsNeverExposeTheUrlOrAllowPlaintext(string raw)
    {
        var config = new ConfigurationManager { ["ConnectionStrings:DefaultConnection"] = raw };
        var error = Assert.Throws<InvalidOperationException>(() => PostgresConnection.Resolve(config, false));
        Assert.DoesNotContain("private-marker", error.ToString());
    }

    [Fact]
    public void NativeNeonFormatKeepsExplicitPoolSize()
    {
        var parsed = new NpgsqlConnectionStringBuilder(SecureConnection(
            "Host=ep-test.neon.tech;Database=db;SSL Mode=Require;Maximum Pool Size=6"));
        Assert.Equal(SslMode.VerifyFull, parsed.SslMode);
        Assert.Equal(6, parsed.MaxPoolSize);
    }

    [Theory]
    [InlineData("SSL Mode=Prefer")]
    [InlineData("SSL Mode=Require")]
    [InlineData("SSL Mode=VerifyCA")]
    [InlineData("SSL Mode=VerifyFull;Include Error Detail=true")]
    [InlineData("SSL Mode=VerifyFull;Log Parameters=true")]
    [InlineData("InvalidOption=private-marker")]
    public void RefusesUnsafeDatabaseSettingsWithoutEchoingInput(string options)
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            SecureConnection($"Host=db;Database=app;{options}"));
        Assert.DoesNotContain("private-marker", error.ToString());
    }

    [Fact]
    public void RequiresVerifiedTlsEvenOnKerberosHosts()
    {
        var connection = new NpgsqlConnectionStringBuilder(
            SecureConnection("Host=db;Database=app;SSL Mode=VerifyFull"));
        Assert.Equal(SslMode.VerifyFull, connection.SslMode);
        Assert.Equal(GssEncryptionMode.Disable, connection.GssEncryptionMode);
    }
}
