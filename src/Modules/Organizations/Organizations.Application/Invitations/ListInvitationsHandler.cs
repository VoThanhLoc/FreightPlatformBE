using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Invitations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Invitations;

/// <summary>Invitations of an organization, newest first, optionally by status (ORGANIZATIONS.INVITATION.READ).</summary>
public sealed class ListInvitationsHandler(
    OrganizationAccessGuard guard,
    IOrganizationInvitationRepository invitations,
    IOrganizationReadStore readStore,
    IDateTimeProvider clock)
{
    public async Task<Result<PagedResult<OrganizationInvitationDto>>> HandleAsync(Guid organizationId, string? status, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.InvitationRead, requireActiveOrganization: false, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationInvitationDto>>(access.Error);
        }

        InvitationStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumCode.TryParse<InvitationStatus>(status, out var parsed))
            {
                return Result.Failure<PagedResult<OrganizationInvitationDto>>(OrganizationErrors.InvitationStatusInvalid);
            }

            statusFilter = parsed;
        }

        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<OrganizationInvitationDto>>(paging.Error);
        }

        var now = clock.UtcNow;
        var roles = (await readStore.ListRolesAsync(organizationId, cancellationToken)).ToDictionary(r => r.Id, r => r.Code);
        var result = await invitations.ListAsync(organizationId, statusFilter, now, paging.Value, cancellationToken);
        return Result.Success(result.Map(i => OrganizationInvitationDto.From(i, now, roles)));
    }
}
