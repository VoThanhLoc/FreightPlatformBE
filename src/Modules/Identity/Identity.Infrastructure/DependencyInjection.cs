using BuildingBlocks.Infrastructure.Persistence;
using Identity.Application;
using Identity.Application.Abstractions;
using Identity.Contracts;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Identity module: its DbContext (schema <c>identity</c>), repositories, password hashing, token services,
    /// options (validated at startup) and use cases.
    /// </summary>
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSqlServerModuleDbContext<IdentityDbContext>(connectionString, IdentityDbContext.SchemaName);

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<JwtOptions>, JwtOptionsValidator>();

        services.AddOptions<PasswordHashingOptions>()
            .Bind(configuration.GetSection(PasswordHashingOptions.SectionName))
            .Validate(o => o.WorkFactor is >= PasswordHashingOptions.MinimumWorkFactor and <= 20, $"Identity:PasswordHashing:WorkFactor must be between {PasswordHashingOptions.MinimumWorkFactor} and 20.")
            .ValidateOnStart();

        services.AddOptions<IdentityPolicyOptions>()
            .Bind(configuration.GetSection(IdentityPolicyOptions.SectionName))
            .Validate(o => o.MaxFailedLoginAttempts >= 1 && o.LockoutDuration > TimeSpan.Zero
                && o.RefreshTokenLifetime > TimeSpan.Zero && o.SessionLifetime >= o.RefreshTokenLifetime
                && o.RefreshTokenReuseGracePeriod >= TimeSpan.Zero && o.RefreshTokenReuseGracePeriod <= TimeSpan.FromMinutes(1), "Invalid Identity policy configuration (RefreshTokenReuseGracePeriod must be between 0 and 00:01:00).")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<IdentityPolicyOptions>>().Value);

        services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
        services.AddSingleton<IRefreshTokenGenerator, RefreshTokenGenerator>();
        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IUserSessionRepository, UserSessionRepository>();
        services.AddScoped<IIdentityUnitOfWork, IdentityUnitOfWork>();

        // Public contract for other modules (read-only account facts); see Identity.Contracts.
        services.AddScoped<IUserDirectory, UserDirectory>();

        services.AddIdentityApplication();
        return services;
    }

    /// <summary>Reports every Jwt configuration problem with guidance (the generic Validate message is only a fallback).</summary>
    private sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
    {
        public ValidateOptionsResult Validate(string? name, JwtOptions options)
        {
            var failures = options.Validate().ToList();
            return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
