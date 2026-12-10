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
/// Explicit ownership transfer (ORGANIZATIONS.OWNERSHIP.TRANSFER: OWNER only). The new owner gains OWNER and the previous
/// owner becomes ADMIN, in one transaction; the organization always has exactly the same number of active owners.
/// </summary>
public sealed partial class TransferOwnershipHandler(
    IOrganizationRepository organizations,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    IUserDirectory users,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<TransferOwnershipHandler> logger)
{
    public async Task<Result<OrganizationMemberDto>> HandleAsync(Guid organizationId, Guid newOwnerMemberId, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Transferring ownership requires an authenticated user.");
        var organization = await organizations.GetAggregateAsync(organizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.NotFound);
        }

        var actor = AggregateAuthorization.Authorize(organization, userId, OrganizationPermissions.OwnershipTransfer);
        if (actor.IsFailure)
        {
            return Result.Failure<OrganizationMemberDto>(actor.Error);
        }

        if (organization.FindMember(newOwnerMemberId) is null)
        {
            return Result.Failure<OrganizationMemberDto>(OrganizationErrors.MemberNotFound);
        }

        var now = clock.UtcNow;
        var newOwner = organization.TransferOwnership(userId, newOwnerMemberId, now);
        auditLog.Add(OrganizationAuditEntry.Record(
            organization.Id, userId, OrganizationAuditAction.OwnershipTransferred, now, newOwner.UserId, newOwner.Id, $"from member {actor.Value.Id}"));

        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error)
        {
            return Result.Failure<OrganizationMemberDto>(error);
        }

        LogTransferred(organization.Id, userId, newOwner.UserId);
        var names = await users.GetFullNamesAsync([newOwner.UserId], cancellationToken);
        return Result.Success(OrganizationMemberDto.From(organization, newOwner, names.GetValueOrDefault(newOwner.UserId)));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Organization {OrganizationId}: ownership transferred from user {PreviousOwnerUserId} to user {NewOwnerUserId}")]
    private partial void LogTransferred(Guid organizationId, Guid previousOwnerUserId, Guid newOwnerUserId);
}
