using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers a business module's DbContext (scoped) for SQL Server, owning <paramref name="schema"/> and the
    /// migrations history table <c>[schema].[__EFMigrationsHistory]</c>. Call once per module from the module's own
    /// registration method; there is no shared or central DbContext.
    /// </summary>
    /// <example>
    /// <code>
    /// services.AddSqlServerModuleDbContext&lt;IdentityDbContext&gt;(connectionString, schema: "identity");
    /// </code>
    /// </example>
    public static IServiceCollection AddSqlServerModuleDbContext<TContext>(
        this IServiceCollection services,
        string connectionString,
        string schema,
        Action<SqlServerDbContextOptionsBuilder>? configureSqlServer = null)
        where TContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        SqlServerModuleOptions.EnsureValidSchema(schema);

        services.AddDbContext<TContext>(options =>
            SqlServerModuleOptions.Configure(options, connectionString, schema, configureSqlServer));

        return services;
    }
}
