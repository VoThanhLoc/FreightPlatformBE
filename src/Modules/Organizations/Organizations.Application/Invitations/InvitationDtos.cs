using BuildingBlocks.Application.Results;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Invitations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Invitations;

public sealed record CreateInvitationCommand(Guid OrganizationId, string? Email, string? PhoneNumber, IReadOnlyList<string>? Roles);

/// <summary>An invitation as shown to the organization. Never contains the token or its hash.</summary>
public sealed record OrganizationInvitationDto(
    Guid Id,
    Guid OrganizationId,
    string RecipientType,
    string Recipient,
    IReadOnlyList<string> Roles,
    string Status,
    DateTimeOffset ExpiresAt,
    Guid InvitedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RespondedAt,
    Guid? RespondedByUserId,
    Guid? RevokedByUserId)
{
    public static OrganizationInvitationDto From(OrganizationInvitation invitation, DateTimeOffset now, IReadOnlyDictionary<Guid, string> roleCodesById) =>
        new(
            invitation.Id,
            invitation.OrganizationId,
            EnumCode.ToCode(invitation.RecipientType),
            invitation.RecipientIdentifier,
            invitation.Roles.Select(r => roleCodesById.GetValueOrDefault(r.OrganizationRoleId)).OfType<string>()
                .OrderByDescending(code => OrganizationRolePolicy.Ranks.GetValueOrDefault(code)).ThenBy(code => code, StringComparer.Ordinal).ToList(),
            EnumCode.ToCode(invitation.StatusAt(now)),
            invitation.ExpiresAt,
            invitation.InvitedByUserId,
            invitation.CreatedAt,
            invitation.RespondedAt,
            invitation.RespondedByUserId,
            invitation.RevokedByUserId);
}

/// <summary>
/// A newly created invitation. <see cref="Token"/> is returned exactly once and cannot be retrieved later. No e-mail or SMS
/// delivery is integrated yet (<see cref="Delivery"/> is <c>NOT_SENT</c>): the inviter shares the token with the recipient.
/// </summary>
public sealed record CreatedInvitationDto(OrganizationInvitationDto Invitation, string Token, string Delivery)
{
    public const string NotSent = "NOT_SENT";

    /// <summary>Never print the token, for example in logs.</summary>
    public override string ToString() => $"{nameof(CreatedInvitationDto)} {{ Invitation = {Invitation.Id}, Delivery = {Delivery} }}";
}

/// <summary>The membership created by accepting an invitation.</summary>
public sealed record InvitationAcceptedDto(Guid OrganizationId, string OrganizationName, Guid MemberId, IReadOnlyList<string> Roles);

internal static class InvitationStatusErrors
{
    /// <summary>The error for responding to an invitation that is no longer pending.</summary>
    public static Error For(InvitationStatus status) => status switch
    {
        InvitationStatus.Expired => OrganizationErrors.InvitationExpired,
        InvitationStatus.Accepted => OrganizationErrors.InvitationAlreadyAccepted,
        InvitationStatus.Rejected => OrganizationErrors.InvitationAlreadyRejected,
        InvitationStatus.Revoked => OrganizationErrors.InvitationRevoked,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "A pending invitation has no error."),
    };
}
