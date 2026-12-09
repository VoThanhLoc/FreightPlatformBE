using Microsoft.Data.SqlClient;

namespace Freight.Api.IntegrationTests.SqlServer;

/// <summary>
/// Creates a uniquely named, empty database for one test and drops it afterwards, so tests never touch FreightPlatformDb.
/// </summary>
internal sealed class TemporaryDatabase : IAsyncDisposable
{
    private readonly string _serverConnectionString;

    private TemporaryDatabase(string serverConnectionString, string name)
    {
        _serverConnectionString = serverConnectionString;
        Name = name;
        ConnectionString = new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = name }.ConnectionString;
    }

    public string Name { get; }

    public string ConnectionString { get; }

    public static async Task<TemporaryDatabase> CreateAsync()
    {
        var database = new TemporaryDatabase(SqlServerFactAttribute.ServerConnectionString, $"FreightPlatformTest_{Guid.NewGuid():N}");
        await database.ExecuteOnServerAsync($"CREATE DATABASE [{database.Name}]");
        return database;
    }

    public async Task<bool> ExistsAsync()
    {
        await using var connection = new SqlConnection(_serverConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT DB_ID(@name)", connection);
        command.Parameters.AddWithValue("@name", Name);
        return await command.ExecuteScalarAsync() is not DBNull and not null;
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await ExecuteOnServerAsync(
            $"IF DB_ID(N'{Name}') IS NOT NULL BEGIN ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}]; END");
    }

    private async Task ExecuteOnServerAsync(string sql)
    {
        await using var connection = new SqlConnection(_serverConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
