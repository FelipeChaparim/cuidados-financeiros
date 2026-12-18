using Microsoft.AspNetCore.WebUtilities;
using Npgsql;

namespace CuidadosFinanceiros.Web.Setup;

internal static class PostgresConnection
{
    internal static string Resolve(IConfiguration configuration, bool published)
    {
        var raw = configuration.GetConnectionString("DefaultConnection")
            ?? configuration.GetConnectionString("PostgreSql");
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException("Configure ConnectionStrings__DefaultConnection.");

        try
        {
            raw = raw.Trim();
            var url = raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase);
            var connection = url ? FromUrl(raw) : new NpgsqlConnectionStringBuilder(raw);
            var neon = connection.Host?.Split(',').Any(host =>
                host.Trim().TrimEnd('.').EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase)) == true;
            if (neon)
            {
                if (connection.SslMode is SslMode.Disable or SslMode.Allow ||
                    (connection.ShouldSerialize("SSL Mode") && connection.SslMode == SslMode.Prefer))
                    throw new FormatException();
                connection.SslMode = SslMode.VerifyFull;
                if (!connection.ShouldSerialize("Maximum Pool Size")) connection.MaxPoolSize = 15;
            }
            if (published || neon || url)
            {
                if (string.IsNullOrWhiteSpace(connection.Host) || string.IsNullOrWhiteSpace(connection.Database)
                    || connection.SslMode != SslMode.VerifyFull || connection.IncludeErrorDetail || connection.LogParameters)
                    throw new FormatException();
                connection.GssEncryptionMode = GssEncryptionMode.Disable;
            }
            return connection.ConnectionString;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException or KeyNotFoundException)
        {
            // Uma exceção do parser pode conter parte da credencial.
            throw new InvalidOperationException("Conexão PostgreSQL inválida. Confira host, banco, TLS e parâmetros.");
        }
    }

    private static NpgsqlConnectionStringBuilder FromUrl(string raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || uri.Host.Length == 0
            || uri.Fragment.Length != 0 || uri.AbsolutePath.Length < 2 || uri.AbsolutePath[1..].Contains('/')
            || uri.Port == 0 || raw.Any(char.IsWhiteSpace))
            throw new FormatException();

        var login = uri.UserInfo.Split(':', 2);
        if (login.Length != 2 || login.Any(string.IsNullOrEmpty)) throw new FormatException();
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = uri.IdnHost,
            Port = uri.Port < 0 ? 5432 : uri.Port,
            Username = Uri.UnescapeDataString(login[0]),
            Password = Uri.UnescapeDataString(login[1]),
            Database = Uri.UnescapeDataString(uri.AbsolutePath[1..]),
            SslMode = SslMode.VerifyFull
        };
        foreach (var (key, values) in QueryHelpers.ParseQuery(uri.Query))
        {
            if (values.Count != 1) throw new FormatException();
            var value = values[0]?.ToLowerInvariant();
            switch (key.ToLowerInvariant())
            {
                case "sslmode" when value is "require" or "verify-ca" or "verify-full":
                    break;
                case "channel_binding" when value is "require" or "prefer":
                    connection.ChannelBinding = value == "require" ? ChannelBinding.Require : ChannelBinding.Prefer;
                    break;
                case "connect_timeout" when int.TryParse(value, out var seconds) && seconds > 0:
                    connection.Timeout = seconds;
                    break;
                case "application_name":
                    connection.ApplicationName = values[0];
                    break;
                default:
                    throw new FormatException();
            }
        }
        return connection;
    }
}
