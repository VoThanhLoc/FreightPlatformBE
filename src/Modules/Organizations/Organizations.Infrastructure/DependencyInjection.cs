using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Organizations.Application;
using Organizations.Application.Abstractions;
using Organizations.Contracts;
using Organizations.Infrastructure.Persistence;
using Organizations.Infrastructure.Persistence.Repositories;
using Organizations.Infrastructure.Security;

namespace Organizations.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the Organizations module: its DbContext (schema <c>organizations</c>), repositories, invitation tokens,
    /// options (validated at startup) and use cases. Requires Identity's <c>IUserDirectory</c> (registered by the Identity
    /// module).
    /// </summary>
    public static IServiceCollection AddOrganizationsModule(this IServiceCollection services, IConfiguration configuration, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSqlServerModuleDbContext<OrganizationsDbContext>(connectionString, OrganizationsDbContext.SchemaName);

        services.AddOptions<OrganizationsOptions>()
            .Bind(configuration.GetSection(OrganizationsOptions.SectionName))
            .Validate(
                o => o.InvitationLifetime >= TimeSpan.FromHours(1) && o.InvitationLifetime <= TimeSpan.FromDays(30),
                "Organizations:InvitationLifetime must be between 01:00:00 and 30.00:00:00.")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<OrganizationsOptions>>().Value);

        services.AddSingleton<IInvitationTokenGenerator, InvitationTokenGenerator>();

        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IOrganizationInvitationRepository, OrganizationInvitationRepository>();
        services.AddScoped<IOrganizationDocumentRepository, OrganizationDocumentRepository>();
        services.AddScoped<IOrganizationAddressRepository, OrganizationAddressRepository>();
        services.AddScoped<IOrganizationAuditLog, OrganizationAuditLog>();
        services.AddScoped<IOrganizationReadStore, OrganizationReadStore>();
        services.AddScoped<IOrganizationsUnitOfWork, OrganizationsUnitOfWork>();

        // Public contract for other modules (read-only).
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();

        services.AddOrganizationsApplication();
        return services;
    }
}
