using Microsoft.Extensions.DependencyInjection;
using Organizations.Application.Addresses;
using Organizations.Application.Common;
using Organizations.Application.Documents;
using Organizations.Application.Invitations;
using Organizations.Application.Members;
using Organizations.Application.Organizations;

namespace Organizations.Application;

public static class DependencyInjection
{
    /// <summary>Registers the Organizations use cases (scoped: they share the request's unit of work).</summary>
    public static IServiceCollection AddOrganizationsApplication(this IServiceCollection services)
    {
        services.AddScoped<OrganizationAccessGuard>();

        services.AddScoped<CreateOrganizationHandler>();
        services.AddScoped<GetOrganizationHandler>();
        services.AddScoped<UpdateOrganizationHandler>();
        services.AddScoped<ListMyOrganizationsHandler>();
        services.AddScoped<ListOrganizationRolesHandler>();
        services.AddScoped<SearchOrganizationDirectoryHandler>();

        services.AddScoped<ListMembersHandler>();
        services.AddScoped<GetMemberHandler>();
        services.AddScoped<ChangeMemberStatusHandler>();
        services.AddScoped<MemberRolesHandler>();
        services.AddScoped<TransferOwnershipHandler>();

        services.AddScoped<CreateInvitationHandler>();
        services.AddScoped<ListInvitationsHandler>();
        services.AddScoped<RevokeInvitationHandler>();
        services.AddScoped<RespondToInvitationHandler>();

        services.AddScoped<RegisterDocumentHandler>();
        services.AddScoped<ArchiveDocumentHandler>();
        services.AddScoped<DocumentQueriesHandler>();

        services.AddScoped<ManageAddressHandler>();
        services.AddScoped<AddressQueriesHandler>();
        return services;
    }
}
