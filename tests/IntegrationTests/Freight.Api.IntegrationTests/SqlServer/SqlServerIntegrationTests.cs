using BuildingBlocks.Infrastructure.Persistence;
using Freight.Api.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Freight.Api.IntegrationTests.SqlServer;

/// <summary>Real SQL Server verification (opt-in, see <see cref="SqlServerFactAttribute"/>).</summary>
public sealed class SqlServerIntegrationTests
{
    [SqlServerFact]
    public async Task Readiness_is_healthy_against_a_real_database()
    {
        await using var database = await TemporaryDatabase.CreateAsync();
        await using var factory = new FreightApiFactory("Production", database.ConnectionString);

        var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [SqlServerFact]
    public async Task Readiness_is_unhealthy_when_the_database_does_not_exist()
    {
        var missingDatabase = new SqlConnectionStringBuilder(SqlServerFactAttribute.ServerConnectionString)
        {
            InitialCatalog = $"FreightPlatformMissing_{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var factory = new FreightApiFactory("Production", missingDatabase);
        var client = factory.CreateClient();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var response = await client.GetAsync("/health/ready");
        stopwatch.Stop();

        Assert.Equal(503, (int)response.StatusCode);
        // The probe must report SQL Server's own error (4060) rather than being cancelled by the 5 s check timeout,
        // which happens if SqlClient retries the "transient" login failure.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Readiness took {stopwatch.Elapsed.TotalMilliseconds:N0} ms.");
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains("threw an unhandled exception", StringComparison.Ordinal));
        Assert.Contains(factory.Logs.Entries, e => e.Exception is SqlException { Number: 4060 });
    }

    [SqlServerFact]
    public async Task Module_context_creates_its_tables_and_history_table_in_its_own_schema()
    {
        await using var database = await TemporaryDatabase.CreateAsync();
        var services = new ServiceCollection()
            .AddSqlServerModuleDbContext<ProbeModuleDbContext>(database.ConnectionString, "probe_module");
        await using var provider = services.BuildServiceProvider();
        await using (var scope = provider.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<ProbeModuleDbContext>();
            await context.Database.EnsureCreatedAsync();
            await context.GetService<IHistoryRepository>().CreateIfNotExistsAsync();

            context.Probes.Add(new Probe { Id = Guid.NewGuid() });
            await context.SaveChangesAsync();
            Assert.Equal(1, await context.Probes.CountAsync());
        }

        var tables = await QueryTablesAsync(database.ConnectionString);
        Assert.Contains("probe_module.Probes", tables);
        Assert.Contains("probe_module.__EFMigrationsHistory", tables);
        Assert.DoesNotContain(tables, t => t.StartsWith("dbo.", StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task Temporary_databases_are_removed_after_use()
    {
        var database = await TemporaryDatabase.CreateAsync();
        Assert.True(await database.ExistsAsync());

        await database.DisposeAsync();

        Assert.False(await database.ExistsAsync());
    }

    private static async Task<List<string>> QueryTablesAsync(string connectionString)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT s.name + '.' + t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var tables = new List<string>();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        return tables;
    }

    private sealed class Probe
    {
        public Guid Id { get; set; }
    }

    private sealed class ProbeModuleDbContext(DbContextOptions<ProbeModuleDbContext> options) : ModuleDbContext(options)
    {
        public DbSet<Probe> Probes => Set<Probe>();
    }
}
