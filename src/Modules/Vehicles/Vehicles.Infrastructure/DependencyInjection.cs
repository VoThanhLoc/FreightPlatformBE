using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Vehicles.Application;
using Vehicles.Application.Abstractions;
using Vehicles.Infrastructure.Persistence;
using Vehicles.Infrastructure.Persistence.Repositories;

namespace Vehicles.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Vehicles module: its DbContext (schema <c>vehicles</c>), repositories and use cases. Requires Identity's
    /// <c>IUserDirectory</c> and Organizations' <c>IOrganizationDirectory</c> (registered by those modules).
    /// </summary>
    public static IServiceCollection AddVehiclesModule(this IServiceCollection services, string connectionString)
    {
        services.AddSqlServerModuleDbContext<VehiclesDbContext>(connectionString, VehiclesDbContext.SchemaName);

        services.AddScoped<IVehicleRepository, VehicleRepository>();
        services.AddScoped<IVehicleMasterData, VehicleMasterData>();
        services.AddScoped<IVehicleDocumentRepository, VehicleDocumentRepository>();
        services.AddScoped<IInspectionReminderRepository, InspectionReminderRepository>();
        services.AddScoped<IVehicleAuditLog, VehicleAuditLog>();
        services.AddScoped<IVehicleReadStore, VehicleReadStore>();
        services.AddScoped<IVehiclesUnitOfWork, VehiclesUnitOfWork>();

        services.AddVehiclesApplication();
        return services;
    }
}
