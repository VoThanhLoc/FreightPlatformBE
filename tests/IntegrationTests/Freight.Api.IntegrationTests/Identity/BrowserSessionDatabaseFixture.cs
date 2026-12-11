using Freight.Api.IntegrationTests.SqlServer;
using Freight.Api.IntegrationTests.Support;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>
/// A temporary database migrated with the Identity migrations, served by a Production host whose browser-session
/// allow-list is <see cref="BrowserApiFactory.AppOrigin"/>. Does nothing when the opt-in SQL Server variable is not set.
/// </summary>
public sealed class BrowserSessionDatabaseFixture : IAsyncLifetime
{
    private TemporaryDatabase? _database;

    public BrowserApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvironmentVariable)))
        {
            return;
        }

        _database = await TemporaryDatabase.CreateAsync();
        Factory = new BrowserApiFactory("Production", _database.ConnectionString);
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IdentityDbContext>().Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (_database is null)
        {
            return;
        }

        await Factory.DisposeAsync();
        await _database.DisposeAsync();
    }

    public async Task WithContextAsync(Func<IdentityDbContext, Task> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }

    public async Task ExecuteSqlAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(_database!.ConnectionString);
        await connection.OpenAsync();
        await using var command = new Microsoft.Data.SqlClient.SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }
}
