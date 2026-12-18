using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using CuidadosFinanceiros.Infrastructure.Persistence;
using CuidadosFinanceiros.Web.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

internal sealed class TestApplication(string connectionString, string? pickupDirectory = null, TimeProvider? clock = null) : WebApplicationFactory<Program>
{
    internal const string Password = "senha Inicial! 123";
    internal readonly TestEmail Email = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = connectionString,
            ["Email:PublicOrigin"] = "https://localhost",
            ["Email:From"] = "acesso@example.test",
            ["Email:PickupDirectory"] = pickupDirectory ?? ".local/mail-test"
        }));
        builder.ConfigureServices(services =>
        {
            if (clock is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(clock);
            }
            if (pickupDirectory is null)
            {
                services.RemoveAll<IAccountEmail>();
                services.AddSingleton<IAccountEmail>(Email);
            }
        });
    }

    internal HttpClient NewBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    internal async Task<T> WithDatabaseAsync<T>(Func<ApplicationDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    internal static string NewAddress() => $"{Guid.NewGuid():N}@example.test";

    internal async Task<Uri> RegisterAsync(HttpClient browser, string address)
    {
        using var response = await SubmitAsync(browser, "/conta/cadastro",
            ("Email", address), ("Password", Password), ("ConfirmPassword", Password));
        Assert.Contains("Confirmação de cadastro", await HtmlAsync(response));
        return Email.GetLink(address, "Confirme seu e-mail");
    }

    internal static Task<HttpResponseMessage> ConfirmAsync(HttpClient browser, Uri link, string antiforgery)
    {
        var (userId, code) = ReadLink(link);
        return PostAsync(browser, "/conta/confirmar", antiforgery, ("UserId", userId), ("Code", code));
    }

    internal async Task<Guid> ActivateAsync(HttpClient browser, string address)
    {
        var confirmation = await RegisterAsync(browser, address);
        var antiforgery = await AntiforgeryAsync(browser, confirmation.PathAndQuery);
        using var result = await ConfirmAsync(browser, confirmation, antiforgery);
        Assert.Contains("Conta confirmada", await HtmlAsync(result));
        return Guid.Parse(ReadLink(confirmation).UserId);
    }

    internal static Task<HttpResponseMessage> LoginAsync(HttpClient browser, string address, string password = Password,
        string returnUrl = "") => SubmitAsync(browser, "/conta/entrar",
            ("Email", address), ("Password", password), ("ReturnUrl", returnUrl));

    internal static async Task<HttpResponseMessage> SubmitAsync(HttpClient browser, string route,
        params (string Name, string Value)[] fields)
    {
        var antiforgery = await AntiforgeryAsync(browser, route);
        return await PostAsync(browser, route, antiforgery, fields);
    }

    internal static Task<HttpResponseMessage> PostAsync(HttpClient browser, string route, string antiforgery,
        params (string Name, string Value)[] fields)
    {
        var values = fields.Select(field => KeyValuePair.Create(field.Name, field.Value))
            .Append(KeyValuePair.Create("__RequestVerificationToken", antiforgery));
        return browser.PostAsync(route, new FormUrlEncodedContent(values));
    }

    internal static async Task<string> AntiforgeryAsync(HttpClient browser, string route)
    {
        using var page = await browser.GetAsync(route);
        var html = await HtmlAsync(page);
        var token = Regex.Match(html, """name="__RequestVerificationToken"[^>]*?value="([^"]+)\x22""");
        Assert.True(token.Success, $"Campo antifalsificação ausente em {new Uri(browser.BaseAddress!, route).AbsolutePath}.");
        return token.Groups[1].Value;
    }

    internal static async Task<string> HtmlAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    internal static (string UserId, string Code) ReadLink(Uri link)
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(link.Query);
        return (query["userId"].ToString(), query["code"].ToString());
    }
}

internal sealed class TestEmail : IAccountEmail
{
    private readonly ConcurrentQueue<(string Recipient, string Subject, Uri Link)> sent = new();
    internal Exception? SendFailure { get; set; }

    public Task SendAsync(string recipient, string subject, string instruction, string link, CancellationToken cancellationToken)
    {
        if (SendFailure is not null)
            throw SendFailure;

        sent.Enqueue((recipient, subject, new Uri(link)));
        return Task.CompletedTask;
    }

    internal Uri GetLink(string address, string subject) =>
        sent.Last(message => message.Recipient == address && message.Subject == subject).Link;

    internal int CountFor(string address) => sent.Count(message => message.Recipient == address);
}
