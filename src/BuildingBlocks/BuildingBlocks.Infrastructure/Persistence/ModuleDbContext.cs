using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Base class for a business module's DbContext. Each module owns exactly one context, one database schema and its own
/// migrations; contexts never contain entities of another module.
/// </summary>
/// <remarks>
/// The module schema is declared once, at registration
/// (<see cref="PersistenceServiceCollectionExtensions.AddSqlServerModuleDbContext{TContext}"/>), which places the
/// migrations history table in that schema. This base class applies the same schema as the model's default schema,
/// so tables, the history table and generated migrations always agree. A context configured any other way fails fast.
/// </remarks>
public abstract class ModuleDbContext : DbContext
{
    private readonly string _schema;

    protected ModuleDbContext(DbContextOptions options)
        : base(options)
    {
        var schema = options.Extensions
            .OfType<RelationalOptionsExtension>()
            .Select(extension => extension.MigrationsHistoryTableSchema)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

        _schema = schema ?? throw new InvalidOperationException(
            $"{GetType().Name} has no module schema. Configure it with {nameof(PersistenceServiceCollectionExtensions.AddSqlServerModuleDbContext)} " +
            $"or {nameof(SqlServerModuleOptions)}.{nameof(SqlServerModuleOptions.Configure)}.");
    }

    /// <summary>The database schema owned by this module, for example <c>identity</c>.</summary>
    public string Schema => _schema;

    /// <summary>
    /// Applies the module's default schema. Derived contexts must call the base implementation and then apply their
    /// own entity configurations, typically with <see cref="ModelBuilder.ApplyConfigurationsFromAssembly"/>.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(_schema);
        base.OnModelCreating(modelBuilder);
    }
}
