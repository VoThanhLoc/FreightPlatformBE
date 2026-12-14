using Drivers.Application.Access;
using Drivers.Application.Affiliations;
using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Drivers.Application.Documents;
using Drivers.Application.Eligibility;
using Drivers.Application.Licenses;
using Drivers.Application.Profiles;
using Drivers.Application.Verification;
using Drivers.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Drivers.Application;

public static class DependencyInjection
{
    /// <summary>Registers the Drivers use cases (scoped: they share the request's unit of work and caller).</summary>
    public static IServiceCollection AddDriversApplication(this IServiceCollection services)
    {
        services.AddScoped<DriverCallerResolver>();
        services.AddScoped<DriverContextLoader>();
        services.AddScoped<DriverEligibilityEvaluator>();

        services.AddScoped<DriverProfileHandler>();
        services.AddScoped<LicenseHandler>();
        services.AddScoped<DriverDocumentHandler>();
        services.AddScoped<AffiliationHandler>();
        services.AddScoped<AssignmentHandler>();
        services.AddScoped<CheckDriverEligibilityHandler>();
        services.AddScoped<DriverVerificationHandler>();

        // Public contracts for other modules.
        services.AddScoped<IDriverEligibilityService, DriverEligibilityService>();
        services.AddScoped<IDriverAffiliationAuthorization, AffiliationManagementAuthorization>();
        return services;
    }
}
