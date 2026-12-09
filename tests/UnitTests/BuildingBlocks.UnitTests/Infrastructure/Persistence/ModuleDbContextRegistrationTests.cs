using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.UnitTests.Infrastructure.Persistence;

/// <summary>
/// Deterministic tests: no database connection is opened. EF Core builds the model and generates SQL scripts offline.
/// </summary>
public sealed class ModuleDbContextRegistrationTests
{
    // Never opened by these tests; only inspected.
    private const string ConnectionString = "Server=unit-test-host;Database=UnitTestDb;Trusted_Connection=True;TrustServerCertificate=True";

    private static ServiceProvider BuildProvider(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        register(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private static TContext Resolve<TContext>(ServiceProvider provider, out IServiceScope scope)
        where TContext : notnull
    {
        scope = provider.CreateScope();
        return scope.ServiceProvider.GetRequiredService<TContext>();
    }

    [Fact]
    public void Registers_the_context_as_scoped()
    {
        var services = new ServiceCollection();

        services.AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, "alpha");

        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(AlphaModuleDbContext));
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public void Uses_the_SqlServer_provider_and_the_given_connection_string()
    {
        using var provider = BuildProvider(s => s.AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, "alpha"));
        var context = Resolve<AlphaModuleDbContext>(provider, out var scope);
        using var _ = scope;

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", context.Database.ProviderName);
        Assert.True(context.Database.IsSqlServer());
        // SqlClient normalizes keywords (Server -> Data Source), so compare the parsed values.
        var configured = new SqlConnectionStringBuilder(context.Database.GetConnectionString());
        Assert.Equal("unit-test-host", configured.DataSource);
        Assert.Equal("UnitTestDb", configured.InitialCatalog);
        Assert.True(configured.IntegratedSecurity);
    }

    [Fact]
    public void Places_the_migrations_history_table_in_the_module_schema()
    {
        using var provider = BuildProvider(s => s.AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, "alpha"));
        var context = Resolve<AlphaModuleDbContext>(provider, out var scope);
        using var _ = scope;

        var relational = context.GetService<IDbContextOptions>().Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Equal("alpha", relational.MigrationsHistoryTableSchema);
        Assert.Equal("__EFMigrationsHistory", relational.MigrationsHistoryTableName);

        var historyScript = context.GetService<IHistoryRepository>().GetCreateScript();
        Assert.Contains("[alpha].[__EFMigrationsHistory]", historyScript, StringComparison.Ordinal);
    }

    [Fact]
    public void Applies_the_module_schema_as_default_schema()
    {
        using var provider = BuildProvider(s => s.AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, "alpha"));
        var context = Resolve<AlphaModuleDbContext>(provider, out var scope);
        using var _ = scope;

        Assert.Equal("alpha", context.Schema);
        Assert.Equal("alpha", context.Model.GetDefaultSchema());
        Assert.Equal("alpha", context.Model.FindEntityType(typeof(TestItem))!.GetSchema());

        var createScript = context.Database.GenerateCreateScript();
        Assert.Contains("CREATE SCHEMA [alpha]", createScript, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [alpha].[TestItems]", createScript, StringComparison.Ordinal);
        Assert.DoesNotContain("[dbo]", createScript, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_module_context_is_registered_independently_with_its_own_schema()
    {
        using var provider = BuildProvider(s => s
            .AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, "alpha")
            .AddSqlServerModuleDbContext<BetaModuleDbContext>(ConnectionString, "beta"));
        using var scope = provider.CreateScope();

        var alpha = scope.ServiceProvider.GetRequiredService<AlphaModuleDbContext>();
        var beta = scope.ServiceProvider.GetRequiredService<BetaModuleDbContext>();

        Assert.Equal("alpha", alpha.Model.GetDefaultSchema());
        Assert.Equal("beta", beta.Model.GetDefaultSchema());
        Assert.Contains("[beta].[__EFMigrationsHistory]", beta.GetService<IHistoryRepository>().GetCreateScript(), StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE [beta].[TestItems]", beta.Database.GenerateCreateScript(), StringComparison.Ordinal);
        Assert.DoesNotContain("[alpha]", beta.Database.GenerateCreateScript(), StringComparison.Ordinal);
    }

    [Fact]
    public void Optional_provider_configuration_is_applied()
    {
        using var provider = BuildProvider(s => s.AddSqlServerModuleDbContext<AlphaModuleDbContext>(
            ConnectionString, "alpha", sqlServer => sqlServer.CommandTimeout(42)));
        var context = Resolve<AlphaModuleDbContext>(provider, out var scope);
        using var _ = scope;

        Assert.Equal(42, context.Database.GetCommandTimeout());
        Assert.Equal("alpha", context.Model.GetDefaultSchema());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Identity")]
    [InlineData("1identity")]
    [InlineData("identity-module")]
    [InlineData("identity;DROP TABLE x")]
    [InlineData("dbo")]
    public void Rejects_invalid_schema_names(string schema)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new ServiceCollection().AddSqlServerModuleDbContext<AlphaModuleDbContext>(ConnectionString, schema));
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("organizations")]
    [InlineData("administration")]
    [InlineData("module_2")]
    public void Accepts_valid_schema_names(string schema)
    {
        SqlServerModuleOptions.EnsureValidSchema(schema);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_a_missing_connection_string(string connectionString)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new ServiceCollection().AddSqlServerModuleDbContext<AlphaModuleDbContext>(connectionString, "alpha"));
    }

    [Fact]
    public void A_module_context_configured_without_a_module_schema_fails_fast()
    {
        var options = new DbContextOptionsBuilder<AlphaModuleDbContext>().UseSqlServer(ConnectionString).Options;

        var exception = Assert.Throws<InvalidOperationException>(() => new AlphaModuleDbContext(options));

        Assert.Contains(nameof(PersistenceServiceCollectionExtensions.AddSqlServerModuleDbContext), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Shared_options_helper_configures_a_context_identically_for_design_time_use()
    {
        var builder = new DbContextOptionsBuilder<AlphaModuleDbContext>();
        SqlServerModuleOptions.Configure(builder, ConnectionString, "alpha");

        using var context = new AlphaModuleDbContext(builder.Options);

        Assert.Equal("alpha", context.Model.GetDefaultSchema());
        Assert.Contains("[alpha].[__EFMigrationsHistory]", context.GetService<IHistoryRepository>().GetCreateScript(), StringComparison.Ordinal);
    }
}
