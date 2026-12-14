using Identity.Application.Authentication;
using Identity.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace Identity.Application;

public static class DependencyInjection
{
    /// <summary>Registers the Identity use cases (scoped: they share the request's unit of work).</summary>
    public static IServiceCollection AddIdentityApplication(this IServiceCollection services)
    {
        services.AddScoped<RegisterHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<RefreshTokenHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<LogoutAllHandler>();
        services.AddScoped<ChangePasswordHandler>();
        services.AddScoped<GetUserHandler>();
        services.AddScoped<LookupUserHandler>();
        services.AddScoped<UserPermissionService>();
        return services;
    }
}
