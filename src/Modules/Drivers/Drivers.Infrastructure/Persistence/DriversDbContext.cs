using BuildingBlocks.Infrastructure.Persistence;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Documents;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using Drivers.Domain.Reminders;
using Microsoft.EntityFrameworkCore;

namespace Drivers.Infrastructure.Persistence;

/// <summary>
/// The Drivers module's DbContext. Owns schema <c>drivers</c> only. Identity users, Organizations organizations and Vehicles
/// vehicles are referenced by id (user, organization, vehicle, actor columns) without foreign keys: no other module's table
/// is mapped.
/// </summary>
public sealed class DriversDbContext(DbContextOptions<DriversDbContext> options) : ModuleDbContext(options)
{
    public const string SchemaName = "drivers";

    public DbSet<LicenseClass> LicenseClasses => Set<LicenseClass>();

    public DbSet<Driver> Drivers => Set<Driver>();

    public DbSet<DriverLicense> DriverLicenses => Set<DriverLicense>();

    public DbSet<DriverAffiliation> DriverAffiliations => Set<DriverAffiliation>();

    public DbSet<DriverVehicleAssignment> DriverVehicleAssignments => Set<DriverVehicleAssignment>();

    public DbSet<ConcurrencyLock> ConcurrencyLocks => Set<ConcurrencyLock>();

    public DbSet<DriverDocument> DriverDocuments => Set<DriverDocument>();

    public DbSet<LicenseExpiryReminder> LicenseExpiryReminders => Set<LicenseExpiryReminder>();

    public DbSet<DriverAuditEntry> DriverAuditEntries => Set<DriverAuditEntry>();

    /// <summary>
    /// EF Core's own "save failed" log entry is disabled, as in the Organizations and Vehicles modules: SQL Server's
    /// duplicate-key message quotes the key value (here a licence number). Unique and concurrency violations are expected
    /// outcomes of <see cref="DriversUnitOfWork"/> (409s); any other failure reaches the global exception handler, which
    /// logs it once.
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
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DriversDbContext).Assembly);
    }
}
