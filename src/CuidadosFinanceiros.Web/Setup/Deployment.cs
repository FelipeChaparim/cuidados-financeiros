using System.Net;
using CuidadosFinanceiros.Infrastructure.Persistence;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;

namespace CuidadosFinanceiros.Web.Setup;

public sealed record DemoAccess(bool Enabled);

internal static class Deployment
{
    internal static void Configure(WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        if (string.Equals(config["FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Use somente TrustedProxy para encaminhamento.");
        builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
        PostgresConnection.Resolve(config, published: true);
        if (config.GetValue<bool>("RENDER"))
        {
            var host = config["RENDER_EXTERNAL_HOSTNAME"];
            if (string.IsNullOrWhiteSpace(host) || Uri.CheckHostName(host) != UriHostNameType.Dns ||
                !host.EndsWith(".onrender.com", StringComparison.OrdinalIgnoreCase) ||
                !int.TryParse(config["PORT"] ?? "10000", out var port) || port is < 1 or > 65535 ||
                !string.IsNullOrWhiteSpace(config["TrustedProxy"]))
                throw new InvalidOperationException("Confira RENDER_EXTERNAL_HOSTNAME, PORT e remova TrustedProxy no Render.");
            builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
            config["AllowedHosts"] = host;
            config["Email:PublicOrigin"] = $"https://{host}";
        }
        var hosts = config["AllowedHosts"]?.Split(';', StringSplitOptions.TrimEntries) ?? [];
        if (!Uri.TryCreate(config["Email:PublicOrigin"], UriKind.Absolute, out var origin)
            || !hosts.Contains(origin.Host, StringComparer.OrdinalIgnoreCase)
            || hosts.Any(h => Uri.CheckHostName(h) == UriHostNameType.Unknown || h.Contains('*')))
            throw new InvalidOperationException("Defina AllowedHosts com nomes explícitos incluindo a origem pública.");
        var keys = config["DataProtection:KeyRingPath"] ?? "";
        if (!Path.IsPathFullyQualified(keys))
            throw new InvalidOperationException("Configure um caminho absoluto persistente para as chaves.");
        var webRoot = builder.Environment.WebRootPath ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
        var relative = Path.GetRelativePath(webRoot, keys);
        if (!Path.IsPathRooted(relative) && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            throw new InvalidOperationException("Armazene as chaves fora da área pública.");

        if (config["TrustedProxy"] is { Length: > 0 } address)
        {
            if (!IPAddress.TryParse(address, out var proxy))
                throw new InvalidOperationException("TrustedProxy deve ser o IP do proxy imediato.");
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
                options.KnownProxies.Add(proxy);
                options.ForwardLimit = 1;
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            });
        }
    }

    internal static async Task<IResult> ReadyAsync(ApplicationDbContext db, CancellationToken aborted)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            var applied = await db.Database.GetAppliedMigrationsAsync(timeout.Token);
            if (applied.SequenceEqual(db.Database.GetMigrations()))
                return Results.Text("OK");
        }
        catch (Exception) when (!aborted.IsCancellationRequested)
        {
            // A sonda não divulga erros de conexão nem informações do esquema.
        }
        return Results.Text("Indisponível", statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
