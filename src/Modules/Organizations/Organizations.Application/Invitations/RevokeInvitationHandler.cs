using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Invitations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Invitations;

/// <summary>
/// Revokes a pending invitation (ORGANIZATIONS.INVITATION.MANAGE). The actor must be able to grant every role on the
/// invitation, so a MANAGER cannot revoke an invitation an ADMIN sent with roles above MANAGER.
/// </summary>
public sealed class RevokeInvitationHandler(
    OrganizationAccessGuard guard,
    IOrganizationInvitationRepository invitations,
    IOrganizationReadStore readStore,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IDateTimeProvider clock)
{
    public async Task<Result<OrganizationInvitationDto>> HandleAsync(Guid organizationId, Guid invitationId, CancellationToken cancellationToken)
    {
        var access = await guard.RequireAsync(organizationId, OrganizationPermissions.InvitationManage, requireActiveOrganization: true, cancellationToken);
        if (access.IsFailure)
        {
            return Result.Failure<OrganizationInvitationDto>(access.Error);
        }

        var invitation = await invitations.GetAsync(organizationId, invitationId, cancellationToken);
        if (invitation is null)
        {
            return Result.Failure<OrganizationInvitationDto>(OrganizationErrors.InvitationNotFound);
        }

        var now = clock.UtcNow;
        var status = invitation.StatusAt(now);
        if (status != InvitationStatus.Pending)
        {
            return Result.Failure<OrganizationInvitationDto>(InvitationStatusErrors.For(status));
        }

        var roles = (await readStore.ListRolesAsync(organizationId, cancellationToken)).ToDictionary(r => r.Id, r => r.Code);
        var invitationRoles = invitation.Roles.Select(r => roles.GetValueOrDefault(r.OrganizationRoleId)).OfType<string>().ToList();
        if (!invitationRoles.All(code => OrganizationRolePolicy.CanGrant(access.Value.RoleCodes, code)))
        {
            return Result.Failure<OrganizationInvitationDto>(OrganizationErrors.RoleNotGrantable);
        }

        invitation.Revoke(access.Value.UserId, now);
        auditLog.Add(OrganizationAuditEntry.Record(organizationId, access.Value.UserId, OrganizationAuditAction.InvitationRevoked, now, targetResourceId: invitation.Id));
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationInvitationDto>(error);
        }

        return Result.Success(OrganizationInvitationDto.From(invitation, now, roles));
    }
}
