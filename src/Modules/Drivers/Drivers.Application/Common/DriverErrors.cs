using BuildingBlocks.Application.Results;
using Drivers.Domain.Common;

namespace Drivers.Application.Common;

/// <summary>Expected failures of the Drivers use cases. Messages are client-facing and never contain personal data.</summary>
public static class DriverErrors
{
    /// <summary>Also returned when the caller has no relation to the driver, so driver ids cannot be probed.</summary>
    public static readonly Error NotFound = Error.NotFound("Driver.NotFound", "The driver was not found.");

    public static readonly Error ProfileNotFound = Error.NotFound("Driver.ProfileNotFound", "You have no driver profile yet. Create one with POST /api/drivers/me.");

    public static readonly Error Forbidden = Error.Forbidden("Driver.Forbidden", "You do not have permission to perform this action for this driver.");

    public static readonly Error SelfOnly = Error.Forbidden("Driver.SelfOnly", "Only the driver can perform this action on their own profile.");

    public static readonly Error AlreadyRegistered = Error.Conflict("Driver.AlreadyRegistered", "You already have a driver profile.");

    public static readonly Error AccountNotActive = Error.Failure("Driver.AccountNotActive", "Your user account is not active.");

    public static readonly Error ConcurrentModification = Error.Conflict("Driver.ConcurrentModification", "The driver or assignment was changed by another request at the same time. Reload and try again.");

    public static readonly Error StatusInvalid = Error.Validation("Driver.StatusInvalid", "The driver status must be ACTIVE, INACTIVE or SUSPENDED.");

    public static readonly Error OrganizationNotFound = Error.NotFound("Organization.NotFound", "The organization was not found.");

    public static readonly Error OrganizationForbidden = Error.Forbidden("Organization.Forbidden", "Your roles in this organization do not allow this action.");

    public static readonly Error OrganizationNotActive = Error.Failure("Organization.NotActive", "The organization is not active, so its drivers cannot be changed.");

    public static readonly Error LicenseNotFound = Error.NotFound("License.NotFound", "The licence record was not found.");

    public static readonly Error LicenseClassUnknown = Error.Validation("License.ClassUnknown", "The licence class is unknown. See GET /api/license-classes.");

    public static readonly Error LicenseStatusInvalid = Error.Validation("License.StatusInvalid", "The licence status filter is not valid.");

    public static readonly Error LicenseNumberInUse = Error.Conflict(
        "License.NumberInUse", "This licence number is already pending verification or verified for another driver.");

    public static readonly Error LicenseNumberVerifiedForAnotherDriver = Error.Conflict(
        "License.NumberVerifiedForAnotherDriver",
        "This licence number is already verified for another driver. Reject this record, or resolve the other driver's record first.");

    public static readonly Error DocumentNotFound = Error.NotFound("Document.NotFound", "The document was not found.");

    public static readonly Error DocumentTypeInvalid = Error.Validation("Document.TypeInvalid", "The document type must be DRIVING_LICENSE, HEALTH_CERTIFICATE, IDENTITY_CARD or OTHER.");

    public static readonly Error DocumentStatusInvalid = Error.Validation("Document.StatusInvalid", "The document status filter is not valid.");

    public static readonly Error DocumentNotUsable = Error.Validation("Document.NotUsable", "The referenced document must be one of your DRIVING_LICENSE documents that is not rejected or archived.");

    public static readonly Error AffiliationNotFound = Error.NotFound("Affiliation.NotFound", "The affiliation was not found.");

    public static readonly Error AffiliationTypeInvalid = Error.Validation("Affiliation.TypeInvalid", "The affiliation type must be EMPLOYEE or CONTRACTOR.");

    public static readonly Error AffiliationStatusInvalid = Error.Validation("Affiliation.StatusInvalid", "The affiliation status filter must be ACTIVE, SUSPENDED or TERMINATED.");

    public static readonly Error AffiliationRequiresDriverMember = Error.Failure(
        "Affiliation.RequiresDriverMember",
        "Only a user with a driver profile who is an active member of this organization with the DRIVER role can be affiliated. Invite them with the DRIVER role first.");

    public static readonly Error AssignmentNotFound = Error.NotFound("Assignment.NotFound", "The assignment was not found.");

    public static readonly Error AssignmentTypeInvalid = Error.Validation("Assignment.TypeInvalid", "The assignment type must be PRIMARY or CO_DRIVER.");

    public static readonly Error AssignmentStatusInvalid = Error.Validation("Assignment.StatusInvalid", "The assignment status filter must be ACTIVE, ENDED or CANCELLED.");

    public static readonly Error AssignerInvalid = Error.Validation("Assignment.AssignerInvalid", "Assign as USER (yourself) or as ORGANIZATION with the organization's id.");

    /// <summary>Unknown vehicle, or one the assigning party neither owns nor operates: indistinguishable, so vehicle ids cannot be probed.</summary>
    public static readonly Error VehicleNotFound = Error.NotFound("Vehicle.NotFound", "The vehicle was not found, or the assigning party neither owns it nor operates it under a verified agreement.");

    public static readonly Error VehicleNotActive = Error.Failure("Assignment.VehicleNotActive", "The vehicle is not active.");

    public static readonly Error PlatformConflictOfInterest = Error.Forbidden(
        "Verification.ConflictOfInterest",
        "You cannot review your own licence or a licence of a driver affiliated with an organization you belong to.");

    public static Error Validation(ValidationFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return Error.Validation(failure.Code, failure.Message);
    }

    public static Error DriverNotEligible(IEnumerable<string> reasonCodes) =>
        Error.Failure("Assignment.DriverNotEligible", $"The driver is not eligible to drive this vehicle: {string.Join(", ", reasonCodes)}.");
}
