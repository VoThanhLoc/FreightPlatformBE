using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Shared SQL Server configuration for module DbContexts. Used by dependency injection registration and, if a module
/// ever needs one, by an <c>IDesignTimeDbContextFactory</c>, so both paths configure the context identically.
/// </summary>
public static partial class SqlServerModuleOptions
{
    /// <summary>
    /// Configures <paramref name="options"/> for SQL Server with the module's migrations history table
    /// (<c>[schema].[__EFMigrationsHistory]</c>). Migrations are looked up in the DbContext's own assembly (EF Core default).
    /// </summary>
    /// <param name="options">The options builder to configure.</param>
    /// <param name="connectionString">SQL Server connection string. Read it from configuration; never hard-code it.</param>
    /// <param name="schema">Module schema: lowercase letters, digits and underscores, starting with a letter (for example <c>identity</c>).</param>
    /// <param name="configureSqlServer">Optional provider settings, for example retry on failure or command timeout.</param>
    public static DbContextOptionsBuilder Configure(
        DbContextOptionsBuilder options,
        string connectionString,
        string schema,
        Action<SqlServerDbContextOptionsBuilder>? configureSqlServer = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        EnsureValidSchema(schema);

        return options.UseSqlServer(connectionString, sqlServer =>
        {
            sqlServer.MigrationsHistoryTable(HistoryRepository.DefaultTableName, schema);
            configureSqlServer?.Invoke(sqlServer);
        });
    }

    /// <exception cref="ArgumentException">Thrown when <paramref name="schema"/> is not a valid module schema name.</exception>
    public static void EnsureValidSchema(string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        if (!SchemaPattern().IsMatch(schema) || string.Equals(schema, "dbo", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"'{schema}' is not a valid module schema. Use lowercase letters, digits and underscores, starting with a letter " +
                "(maximum 128 characters); 'dbo' is reserved.",
                nameof(schema));
        }
    }

    [GeneratedRegex("^[a-z][a-z0-9_]{0,127}$", RegexOptions.CultureInvariant)]
    private static partial Regex SchemaPattern();
}
