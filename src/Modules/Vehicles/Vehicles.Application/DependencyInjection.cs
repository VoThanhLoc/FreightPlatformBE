using Microsoft.Extensions.DependencyInjection;
using Vehicles.Application.Access;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Application.Documents;
using Vehicles.Application.Eligibility;
using Vehicles.Application.Inspections;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Verification;
using Vehicles.Application.Vehicles;
using Vehicles.Contracts;

namespace Vehicles.Application;

public static class DependencyInjection
{
    /// <summary>Registers the Vehicles use cases (scoped: they share the request's unit of work and caller).</summary>
    public static IServiceCollection AddVehiclesApplication(this IServiceCollection services)
    {
        services.AddScoped<VehicleCallerResolver>();
        services.AddScoped<VehicleContextLoader>();
        services.AddScoped<PartyDirectory>();
        services.AddScoped<EligibilityEvaluator>();

        services.AddScoped<RegisterVehicleHandler>();
        services.AddScoped<VehicleCommandsHandler>();
        services.AddScoped<VehicleQueriesHandler>();
        services.AddScoped<OwnershipHandler>();
        services.AddScoped<AgreementHandler>();
        services.AddScoped<VehicleDocumentHandler>();
        services.AddScoped<InspectionHandler>();
        services.AddScoped<CheckEligibilityHandler>();
        services.AddScoped<VerificationHandler>();

        // Public contracts for other modules.
        services.AddScoped<IVehicleEligibilityService, VehicleEligibilityService>();
        services.AddScoped<IVehicleDirectory, VehicleDirectory>();
        services.AddScoped<IVehicleAgreementAuthorization, AgreementManagementAuthorization>();
        return services;
    }
}
