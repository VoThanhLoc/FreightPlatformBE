using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Documents;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Infrastructure.Persistence;

/// <summary>
/// The Vehicles module's DbContext. Owns schema <c>vehicles</c> only. Identity users and Organizations organizations are
/// referenced by id (owner, operator, requester, verifier columns) without foreign keys: no other module's table is mapped.
/// </summary>
public sealed class VehiclesDbContext(DbContextOptions<VehiclesDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "vehicles";

    public DbSet<VehicleType> VehicleTypes => Set<VehicleType>();

    public DbSet<VehicleBodyType> VehicleBodyTypes => Set<VehicleBodyType>();

    public DbSet<VehicleTypeBodyType> VehicleTypeBodyTypes => Set<VehicleTypeBodyType>();

    public DbSet<Vehicle> Vehicles => Set<Vehicle>();

    public DbSet<VehicleOwnership> VehicleOwnerships => Set<VehicleOwnership>();

    public DbSet<VehicleOperatingAgreement> VehicleOperatingAgreements => Set<VehicleOperatingAgreement>();

    public DbSet<VehicleInspection> VehicleInspections => Set<VehicleInspection>();

    public DbSet<VehicleDocument> VehicleDocuments => Set<VehicleDocument>();

    public DbSet<InspectionExpiryReminder> InspectionExpiryReminders => Set<InspectionExpiryReminder>();

    public DbSet<VehicleAuditEntry> VehicleAuditEntries => Set<VehicleAuditEntry>();

    /// <summary>
    /// EF Core's own "save failed" log entry is disabled, as in the Organizations module: SQL Server's duplicate-key message
    /// quotes the key value (here a licence plate). Unique and concurrency violations are expected outcomes of
    /// <see cref="VehiclesUnitOfWork"/> (409s); any other failure reaches the global exception handler, which logs it once.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        optionsBuilder.ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.SaveChangesFailed));
        base.OnConfiguring(optionsBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(VehiclesDbContext).Assembly);
    }
}
