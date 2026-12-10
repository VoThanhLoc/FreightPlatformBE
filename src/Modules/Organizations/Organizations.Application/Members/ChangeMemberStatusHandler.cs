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
/// Suspends, reactivates or removes a member (ORGANIZATIONS.MEMBER.MANAGE: OWNER, ADMIN). The actor can only act on members
/// ranked below them and never on themselves, so an ADMIN cannot touch the OWNER or another ADMIN. The last active OWNER is
/// additionally protected by the domain. Removal keeps the membership as history.
/// </summary>
public sealed partial class ChangeMemberStatusHandler(
    IOrganizationRepository organizations,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IUserDirectory users,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<ChangeMemberStatusHandler> logger)
{
    public async Task<Result<OrganizationMemberDto>> HandleAsync(Guid organizationId, Guid memberId, MemberStatusChange change, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Changing a membership requires an authenticated user.");
        var organization = await organizations.GetAggregateAsync(organizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.NotFound);
        }

        var actor = AggregateAuthorization.Authorize(organization, userId, OrganizationPermissions.MemberManage);
        if (actor.IsFailure)
        {
            return Result.Failure<OrganizationMemberDto>(actor.Error);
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

        var now = clock.UtcNow;
        var action = change switch
        {
            MemberStatusChange.Suspend => OrganizationAuditAction.MemberSuspended,
            MemberStatusChange.Reactivate => OrganizationAuditAction.MemberReactivated,
            MemberStatusChange.Remove => OrganizationAuditAction.MemberRemoved,
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
        };

        switch (change)
        {
            case MemberStatusChange.Suspend:
                organization.SuspendMember(target.Id, now);
                break;
            case MemberStatusChange.Reactivate:
                organization.ReactivateMember(target.Id, now);
                break;
            default:
                organization.RemoveMember(target.Id, now);
                break;
        }

        auditLog.Add(OrganizationAuditEntry.Record(organization.Id, userId, action, now, target.UserId, target.Id));
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationMemberDto>(error);
        }

        LogStatusChanged(organization.Id, target.Id, change, userId);
        var names = await users.GetFullNamesAsync([target.UserId], cancellationToken);
        return Result.Success(OrganizationMemberDto.From(organization, target, names.GetValueOrDefault(target.UserId)));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Organization {OrganizationId}: member {MemberId} {Change} by user {ActorUserId}")]
    private partial void LogStatusChanged(Guid organizationId, Guid memberId, MemberStatusChange change, Guid actorUserId);
}
