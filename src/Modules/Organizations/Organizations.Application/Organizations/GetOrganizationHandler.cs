using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Roles;

namespace Organizations.Application.Organizations;

/// <summary>Organization profile and the caller's membership. Any active member (ORGANIZATIONS.ORGANIZATION.READ).</summary>
public sealed class GetOrganizationHandler(OrganizationAccessGuard guard, IOrganizationRepository organizations)
{
    public async Task<Result<OrganizationDto>> HandleAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.OrganizationRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationDto>(access.Error);
        }

        var organization = await organizations.GetProfileAsync(organizationId, cancellationToken);
        return organization is null
            ? Result.Failure<OrganizationDto>(OrganizationErrors.NotFound)
            : Result.Success(OrganizationDto.From(organization, access.Value.MemberId, access.Value.RoleCodes));
    }
}
