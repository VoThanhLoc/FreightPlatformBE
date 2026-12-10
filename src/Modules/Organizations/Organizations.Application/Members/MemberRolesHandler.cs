using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Contracts;
using Microsoft.Extensions.Logging;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;

namespace Organizations.Application.Members;

/// <summary>
/// Assigns or removes an organization role (ORGANIZATIONS.ROLE.ASSIGN: OWNER, ADMIN). Privilege escalation is prevented:
/// the actor can only grant or revoke roles ranked strictly below their own, only on members ranked below them, and never on
/// themselves. OWNER is never granted or revoked here (ownership transfer only). Assignment is idempotent.
/// </summary>
public sealed partial class MemberRolesHandler(
    IOrganizationRepository organizations,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IUserDirectory users,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<MemberRolesHandler> logger)
{
    public Task<Result<OrganizationMemberDto>> AssignAsync(Guid organizationId, Guid memberId, string? roleCode, CancellationToken cancellationToken) =>
        ChangeAsync(organizationId, memberId, roleCode, assign: true, cancellationToken);

    public Task<Result<OrganizationMemberDto>> RemoveAsync(Guid organizationId, Guid memberId, string? roleCode, CancellationToken cancellationToken) =>
        ChangeAsync(organizationId, memberId, roleCode, assign: false, cancellationToken);

    private async Task<Result<OrganizationMemberDto>> ChangeAsync(Guid organizationId, Guid memberId, string? roleCode, bool assign, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Changing roles requires an authenticated user.");
        var organization = await organizations.GetAggregateAsync(organizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.NotFound);
        }

        var actor = AggregateAuthorization.Authorize(organization, userId, OrganizationPermissions.RoleAssign);
        if (actor.IsFailure)
        {
            return Result.Failure<OrganizationMemberDto>(actor.Error);
        }

        var code = roleCode?.Trim().ToUpperInvariant();
        if (code is null || organization.FindRole(code) is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.RoleUnknown);
        }

        var target = organization.FindMember(memberId);
        if (target is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.MemberNotFound);
        }

        if (AggregateAuthorization.CheckCanManage(organization, actor.Value, target) is { } denied)
        {
            return Result.Failure<OrganizationMemberDto>(denied);
        }

        if (!OrganizationRolePolicy.CanGrant(organization.RoleCodesOf(actor.Value), code))
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.RoleNotGrantable);
        }

        var now = clock.UtcNow;
        var changed = assign
            ? organization.AssignRole(target.Id, code, userId, now)
            : organization.RemoveRole(target.Id, code, now);

        if (changed)
        {
            auditLog.Add(OrganizationAuditEntry.Record(
                organization.Id, userId, assign ? OrganizationAuditAction.RoleAssigned : OrganizationAuditAction.RoleRemoved, now, target.UserId, target.Id, code));
            if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
            {
                return Result.Failure<OrganizationMemberDto>(error);
            }

            LogRoleChanged(organization.Id, target.Id, code, assign, userId);
        }

        var names = await users.GetFullNamesAsync([target.UserId], cancellationToken);
        return Result.Success(OrganizationMemberDto.From(organization, target, names.GetValueOrDefault(target.UserId)));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Organization {OrganizationId}: role {RoleCode} on member {MemberId} (assigned: {Assigned}) by user {ActorUserId}")]
    private partial void LogRoleChanged(Guid organizationId, Guid memberId, string roleCode, bool assigned, Guid actorUserId);
}
