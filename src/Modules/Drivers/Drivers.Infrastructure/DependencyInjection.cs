using BuildingBlocks.Infrastructure.Persistence;
using Drivers.Application;
using Drivers.Application.Abstractions;
using Drivers.Infrastructure.Persistence;
using Drivers.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Drivers.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Drivers module: its DbContext (schema <c>drivers</c>), repositories and use cases. Requires Identity's
    /// <c>IUserDirectory</c>, Organizations' <c>IOrganizationDirectory</c> and Vehicles' <c>IVehicleDirectory</c>
    /// (registered by those modules).
    /// </summary>
    public static IServiceCollection AddDriversModule(this IServiceCollection services, string connectionString)
    {
        services.AddSqlServerModuleDbContext<DriversDbContext>(connectionString, DriversDbContext.SchemaName);

        services.AddScoped<IDriverRepository, DriverRepository>();
        services.AddScoped<ILicenseClassCatalog, LicenseClassCatalogStore>();
        services.AddScoped<IDriverDocumentRepository, DriverDocumentRepository>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<IConcurrencyLockRepository, ConcurrencyLockRepository>();
        services.AddScoped<ILicenseReminderRepository, LicenseReminderRepository>();
        services.AddScoped<IDriverAuditLog, DriverAuditLog>();
        services.AddScoped<IDriverReadStore, DriverReadStore>();
        services.AddScoped<IDriversUnitOfWork, DriversUnitOfWork>();

        services.AddDriversApplication();
        return services;
    }
}
