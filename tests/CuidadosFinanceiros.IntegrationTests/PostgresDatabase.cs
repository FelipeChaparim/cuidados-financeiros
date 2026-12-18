using Npgsql;
using Xunit;

namespace CuidadosFinanceiros.IntegrationTests;

public sealed class PostgreSqlFactAttribute : FactAttribute
{
    public PostgreSqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresDatabase.ConnectionVariable)))
            Skip = $"Defina {PostgresDatabase.ConnectionVariable} para executar com PostgreSQL real.";
    }
}

public sealed class PostgresDatabase : IAsyncLifetime
{
    internal const string ConnectionVariable = "CUIDADOSFINANCEIROS_TEST_POSTGRES";
    private readonly string databaseName = $"cuidados_test_{Guid.NewGuid():N}";
    private string? adminConnection;
    private bool created;

    internal string ConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(configured))
            return;

        var admin = new NpgsqlConnectionStringBuilder(configured) { Pooling = false };
        adminConnection = admin.ConnectionString;
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""CREATE DATABASE "{databaseName}" """, connection);
        await command.ExecuteNonQueryAsync();
        created = true;

        admin.Database = databaseName;
        ConnectionString = admin.ConnectionString;
    }

    public async Task DisposeAsync()
    {
        if (!created)
            return;

        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"""DROP DATABASE "{databaseName}" """, connection);
        await command.ExecuteNonQueryAsync();
    }
}
