using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Identity.Contracts;
using Microsoft.Extensions.Logging;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Invitations;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Invitations;

/// <summary>
/// Accepts or rejects an invitation with its token. Both require that the signed-in account (from the access token) has
/// the invitation's recipient identifier, read from Identity's public directory. Acceptance creates the membership with the
/// invited roles and marks the invitation accepted in one transaction; the invitation's row version and the unique index on
/// current memberships make a token usable at most once, even under concurrent requests.
/// </summary>
public sealed partial class RespondToInvitationHandler(
    IOrganizationInvitationRepository invitations,
    IOrganizationRepository organizations,
    IInvitationTokenGenerator tokens,
    IUserDirectory users,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<RespondToInvitationHandler> logger)
{
    public async Task<Result<InvitationAcceptedDto>> AcceptAsync(string? token, CancellationToken cancellationToken)
    {
        var loaded = await LoadForRecipientAsync(token, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<InvitationAcceptedDto>(loaded.Error);
        }

        var (invitation, userId, now) = loaded.Value;
        var organization = await organizations.GetAggregateAsync(invitation.OrganizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<InvitationAcceptedDto>(OrganizationErrors.InvitationNotFound);
        }

        if (!organization.IsActive)
        {
            return Result.Failure<InvitationAcceptedDto>(OrganizationErrors.NotActive);
        }

        if (organization.FindMembershipOf(userId) is not null)
        {
            return Result.Failure<InvitationAcceptedDto>(OrganizationErrors.AlreadyMember);
        }

        var member = organization.AddMember(userId, invitation.Roles.Select(r => r.OrganizationRoleId).ToList(), invitation.InvitedByUserId, now);
        invitation.Accept(userId, now);
        auditLog.Add(OrganizationAuditEntry.Record(organization.Id, userId, OrganizationAuditAction.InvitationAccepted, now, userId, invitation.Id));
        auditLog.Add(OrganizationAuditEntry.Record(organization.Id, userId, OrganizationAuditAction.MemberJoined, now, userId, member.Id));

        // One transaction: membership, roles, invitation outcome and audit entries commit together or not at all.
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), OrganizationErrors.AlreadyMember) is { } error)
        {
            return Result.Failure<InvitationAcceptedDto>(error);
        }

        LogAccepted(organization.Id, invitation.Id, userId);
        return Result.Success(new InvitationAcceptedDto(organization.Id, organization.OrganizationName, member.Id, organization.RoleCodesOf(member)));
    }

    public async Task<Result> RejectAsync(string? token, CancellationToken cancellationToken)
    {
        var loaded = await LoadForRecipientAsync(token, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure(loaded.Error);
        }

        var (invitation, userId, now) = loaded.Value;
        invitation.Reject(userId, now);
        auditLog.Add(OrganizationAuditEntry.Record(invitation.OrganizationId, userId, OrganizationAuditAction.InvitationRejected, now, userId, invitation.Id));
        return SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } error ? Result.Failure(error) : Result.Success();
    }

    /// <summary>Finds the pending invitation for the token and proves that the current user is its recipient.</summary>
    private async Task<Result<(OrganizationInvitation Invitation, Guid UserId, DateTimeOffset Now)>> LoadForRecipientAsync(string? token, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Responding to an invitation requires an authenticated user.");
        if (string.IsNullOrWhiteSpace(token))
        {
            return Result.Failure<(OrganizationInvitation, Guid, DateTimeOffset)>(OrganizationErrors.InvitationTokenRequired);
        }

        var tokenHash = tokens.ComputeHash(token);
        var invitation = tokenHash is null ? null : await invitations.GetByTokenHashAsync(tokenHash, cancellationToken);
        if (invitation is null)
        {
            return Result.Failure<(OrganizationInvitation, Guid, DateTimeOffset)>(OrganizationErrors.InvitationNotFound);
        }

        // The recipient is checked before anything else, so a token holder who is not the recipient learns nothing about the
        // invitation (not even whether it is still pending) and cannot change it.
        var user = await users.GetUserAsync(userId, cancellationToken);
        if (user is not { IsActive: true })
        {
            return Result.Failure<(OrganizationInvitation, Guid, DateTimeOffset)>(OrganizationErrors.AccountInactive);
        }

        if (!invitation.Recipient.Matches(user.NormalizedEmail, user.NormalizedPhoneNumber))
        {
            LogRecipientMismatch(invitation.Id, userId);
            return Result.Failure<(OrganizationInvitation, Guid, DateTimeOffset)>(OrganizationErrors.InvitationRecipientMismatch);
        }

        var now = clock.UtcNow;
        var status = invitation.StatusAt(now);
        if (status != InvitationStatus.Pending)
        {
            if (invitation.MarkExpiredIfDue(now))
            {
                // Best effort: the invitation is reported as expired whether or not this bookkeeping commits.
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return Result.Failure<(OrganizationInvitation, Guid, DateTimeOffset)>(InvitationStatusErrors.For(status));
        }

        return Result.Success((invitation, userId, now));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Organization {OrganizationId}: invitation {InvitationId} accepted by user {UserId}")]
    private partial void LogAccepted(Guid organizationId, Guid invitationId, Guid userId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invitation {InvitationId} presented by user {UserId}, who is not its recipient")]
    private partial void LogRecipientMismatch(Guid invitationId, Guid userId);
}
