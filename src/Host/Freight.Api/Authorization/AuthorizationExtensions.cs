using Microsoft.AspNetCore.Authorization;

namespace Freight.Api.Authorization;

public static class AuthorizationExtensions
{
    /// <summary>
    /// Authorization services: <c>[Authorize(Roles = "...")]</c> for global roles and <c>[HasPermission("...")]</c> for
    /// permissions. Secure-by-default is applied where endpoints are mapped (<see cref="MapSecuredControllers"/>).
    /// </summary>
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddScoped<LookupContextAuthorizer>();
        return services;
    }

    /// <summary>
    /// Maps controllers so every action requires an authenticated user unless it is explicitly marked
    /// <c>[AllowAnonymous]</c>. (A global fallback policy is not used: it would also turn unknown routes into 401
    /// instead of 404.)
    /// </summary>
    public static ControllerActionEndpointConventionBuilder MapSecuredControllers(this WebApplication app) =>
        app.MapControllers().RequireAuthorization();
}
