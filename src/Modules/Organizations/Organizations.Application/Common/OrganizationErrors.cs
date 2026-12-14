using BuildingBlocks.Application.Results;
using Organizations.Domain.Common;

namespace Organizations.Application.Common;

/// <summary>Expected failures of the Organizations use cases. Messages are client-facing.</summary>
public static class OrganizationErrors
{
    /// <summary>Also returned to authenticated users who are not active members, so organization ids cannot be probed.</summary>
    public static readonly Error NotFound = Error.NotFound("Organization.NotFound", "The organization was not found.");

    public static readonly Error Forbidden = Error.Forbidden("Organization.Forbidden", "You do not have permission to perform this action in this organization.");

    public static readonly Error NotActive = Error.Failure("Organization.NotActive", "The organization is not active, so it cannot be changed.");

    public static readonly Error CodeInvalid = Error.Validation("Organization.CodeInvalid", "The organization code must be 3 to 32 letters, digits or single dashes, starting and ending with a letter or digit.");

    public static readonly Error TypeInvalid = Error.Validation("Organization.TypeInvalid", "The organization type must be one of SHIPPER, TRANSPORT_COMPANY, WAREHOUSE_OPERATOR or OTHER.");

    public static readonly Error DirectorySearchInvalid = Error.Validation("OrganizationDirectory.SearchInvalid", "The search text must be 2 to 100 characters.");

    public static readonly Error CodeAlreadyExists =Error.Conflict("Organization.CodeAlreadyExists", "An organization with this code already exists.");

    public static readonly Error ConcurrentModification = Error.Conflict("Organization.ConcurrentModification", "The organization was changed by another request at the same time. Reload and try again.");

    public static readonly Error MemberNotFound = Error.NotFound("OrganizationMember.NotFound", "The member was not found in this organization.");

    public static readonly Error MemberStatusInvalid = Error.Validation("OrganizationMember.StatusInvalid", "The member status filter must be ACTIVE, SUSPENDED or REMOVED.");

    public static readonly Error AlreadyMember = Error.Conflict("OrganizationMember.AlreadyMember", "You are already a member of this organization.");

    public static readonly Error CannotManageSelf = Error.Failure("OrganizationMember.CannotManageSelf", "You cannot change your own membership or roles.");

    public static readonly Error MemberNotManageable = Error.Forbidden("OrganizationMember.NotManageable", "You can only manage members whose highest role ranks below yours.");

    public static readonly Error RoleUnknown = Error.Validation("OrganizationRole.Unknown", "The role does not exist. Use OWNER, ADMIN, MANAGER, DISPATCHER, ACCOUNTANT, DRIVER or MEMBER.");

    public static readonly Error RoleNotGrantable = Error.Forbidden("OrganizationRole.NotGrantable", "You can only grant roles ranked below your own. OWNER is never granted: use an ownership transfer.");

    public static readonly Error InvitationNotFound = Error.NotFound("Invitation.NotFound", "The invitation was not found.");

    public static readonly Error InvitationStatusInvalid = Error.Validation("Invitation.StatusInvalid", "The invitation status filter must be PENDING, ACCEPTED, REJECTED, REVOKED or EXPIRED.");

    public static readonly Error InvitationAlreadyPending = Error.Conflict("Invitation.AlreadyPending", "A pending invitation already exists for this recipient. Revoke it first to send a new one.");

    public static readonly Error InvitationTokenRequired = Error.Validation("Invitation.TokenRequired", "The invitation token is required.");

    public static readonly Error InvitationExpired = Error.Failure("Invitation.Expired", "The invitation has expired. Ask for a new invitation.");

    public static readonly Error InvitationAlreadyAccepted = Error.Failure("Invitation.AlreadyAccepted", "The invitation has already been accepted.");

    public static readonly Error InvitationAlreadyRejected = Error.Failure("Invitation.AlreadyRejected", "The invitation has already been rejected.");

    public static readonly Error InvitationRevoked = Error.Failure("Invitation.Revoked", "The invitation has been revoked.");

    public static readonly Error InvitationRecipientMismatch = Error.Forbidden("Invitation.RecipientMismatch", "This invitation was sent to a different e-mail address or phone number than the one on your account.");

    public static readonly Error AccountInactive = Error.Forbidden("Invitation.AccountInactive", "Your account is not active.");

    public static readonly Error DocumentNotFound = Error.NotFound("Document.NotFound", "The document was not found.");

    public static readonly Error DocumentTypeInvalid = Error.Validation("Document.TypeInvalid", "The document type must be one of BUSINESS_REGISTRATION, TAX_REGISTRATION, TRANSPORT_LICENSE, INSURANCE_CERTIFICATE or OTHER.");

    public static readonly Error DocumentStatusInvalid = Error.Validation("Document.StatusInvalid", "The document status filter must be PENDING_UPLOAD, UPLOADED, VERIFIED, REJECTED or ARCHIVED.");

    public static readonly Error AddressNotFound = Error.NotFound("Address.NotFound", "The address was not found.");

    public static readonly Error AddressTypeInvalid = Error.Validation("Address.TypeInvalid", "The address type must be one of REGISTERED, OFFICE, WAREHOUSE or OTHER.");

    public static readonly Error RegisteredAddressExists = Error.Conflict("Address.RegisteredAddressExists", "The organization already has a registered address. Update it instead.");

    public static Error Validation(ValidationFailure failure) => Error.Validation(failure.Code, failure.Message);
}
