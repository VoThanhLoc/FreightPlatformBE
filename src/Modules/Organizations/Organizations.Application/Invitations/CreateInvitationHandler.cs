using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Microsoft.Extensions.Logging;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Domain.Audit;
using Organizations.Domain.Common;
using Organizations.Domain.Invitations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Invitations;

/// <summary>
/// Invites a person by e-mail or phone (ORGANIZATIONS.INVITATION.MANAGE: OWNER, ADMIN, MANAGER) with roles ranked below the
/// inviter's own (default MEMBER; never OWNER). Whether the recipient already has an account is deliberately not checked or
/// revealed. A 256-bit token is generated; only its hash is stored and the raw token is returned once. Nothing is sent.
/// </summary>
public sealed partial class CreateInvitationHandler(
    IOrganizationRepository organizations,
    IOrganizationInvitationRepository invitations,
    IInvitationTokenGenerator tokens,
    IOrganizationAuditLog auditLog,
    IOrganizationsUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    OrganizationsOptions options,
    ILogger<CreateInvitationHandler> logger)
{
    public async Task<Result<CreatedInvitationDto>> HandleAsync(CreateInvitationCommand command, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new InvalidOperationException("Inviting requires an authenticated user.");
        var organization = await organizations.GetAggregateAsync(command.OrganizationId, cancellationToken);
        if (organization is null)
        {
            return Result.Failure<CreatedInvitationDto>(OrganizationErrors.NotFound);
        }

        var actor = AggregateAuthorization.Authorize(organization, userId, OrganizationPermissions.InvitationManage);
        if (actor.IsFailure)
        {
            return Result.Failure<CreatedInvitationDto>(actor.Error);
        }

        if (!InvitationRecipient.TryCreate(command.Email, command.PhoneNumber, out var recipient, out var failure))
        {
            return Result.Failure<CreatedInvitationDto>(OrganizationErrors.Validation(failure));
        }

        var requested = command.Roles is { Count: > 0 } ? command.Roles : [OrganizationRoleCodes.Member];

        var actorRoles = organization.RoleCodesOf(actor.Value);
        var roles = new List<OrganizationRoleRef>();
        foreach (var requestedCode in requested.Select(c => c?.Trim().ToUpperInvariant()).Distinct())
        {
            var role = requestedCode is null ? null : organization.FindRole(requestedCode);
            if (role is null)
            {
                return Result.Failure<CreatedInvitationDto>(OrganizationErrors.RoleUnknown);
            }

            if (!OrganizationRolePolicy.CanGrant(actorRoles, role.Code))
            {
                return Result.Failure<CreatedInvitationDto>(OrganizationErrors.RoleNotGrantable);
            }

            roles.Add(new OrganizationRoleRef(role.Id, role.Code));
        }

        var now = clock.UtcNow;
        var existing = await invitations.GetPendingAsync(organization.Id, recipient, cancellationToken);
        if (existing is not null)
        {
            if (!existing.MarkExpiredIfDue(now))
            {
                return Result.Failure<CreatedInvitationDto>(OrganizationErrors.InvitationAlreadyPending);
            }

            // Persist the expiry first, so the filtered unique index (one pending invitation per recipient) admits the new one.
            if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken)) is { } expiryError)
            {
                return Result.Failure<CreatedInvitationDto>(expiryError);
            }
        }

        var token = tokens.Generate();
        var invitation = OrganizationInvitation.Create(organization.Id, recipient, token.Hash, roles.Select(r => r.Id).ToList(), userId, now, options.InvitationLifetime);
        invitations.Add(invitation);
        auditLog.Add(OrganizationAuditEntry.Record(
            organization.Id, userId, OrganizationAuditAction.InvitationCreated, now, targetResourceId: invitation.Id,
            details: $"{EnumCode.ToCode(recipient.Type)}; roles {string.Join(',', roles.Select(r => r.Code))}"));

        // A concurrent invitation for the same recipient is caught by the filtered unique index.
        if (SaveResults.ToError(await unitOfWork.SaveChangesAsync(cancellationToken), OrganizationErrors.InvitationAlreadyPending) is { } error)
        {
            return Result.Failure<CreatedInvitationDto>(error);
        }

        LogCreated(organization.Id, invitation.Id, userId);
        var dto = OrganizationInvitationDto.From(invitation, now, roles.ToDictionary(r => r.Id, r => r.Code));
        return Result.Success(new CreatedInvitationDto(dto, token.Value, CreatedInvitationDto.NotSent));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Organization {OrganizationId}: invitation {InvitationId} created by user {UserId} (not delivered: no provider)")]
    private partial void LogCreated(Guid organizationId, Guid invitationId, Guid userId);

    private sealed record OrganizationRoleRef(Guid Id, string Code);
}
