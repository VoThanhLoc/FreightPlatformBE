using BuildingBlocks.Application.Results;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Common;

/// <summary>Expected failures of the Vehicles use cases. Messages are client-facing.</summary>
public static class VehicleErrors
{
    /// <summary>Also returned when the caller has no relation to the vehicle, so vehicle ids cannot be probed.</summary>
    public static readonly Error NotFound = Error.NotFound("Vehicle.NotFound", "The vehicle was not found.");

    public static readonly Error Forbidden = Error.Forbidden("Vehicle.Forbidden", "You do not have permission to perform this action on this vehicle.");

    public static readonly Error PartyNotActive = Error.Failure("Vehicle.PartyNotActive", "The organization that manages this vehicle is not active, so the vehicle cannot be changed.");

    public static readonly Error ConcurrentModification = Error.Conflict("Vehicle.ConcurrentModification", "The vehicle was changed by another request at the same time. Reload and try again.");

    public static readonly Error LicensePlateInvalid = Error.Validation("Vehicle.LicensePlateInvalid", "The licence plate must have 4 to 12 letters and digits (spaces, dashes and dots are ignored), with at least one letter and one digit.");

    public static readonly Error LicensePlateInUse = Error.Conflict("Vehicle.LicensePlateInUse", "A vehicle with this licence plate is already registered.");

    public static readonly Error VehicleTypeUnknown = Error.Validation("Vehicle.VehicleTypeUnknown", "The vehicle type is unknown. See GET /api/vehicle-types.");

    public static readonly Error BodyTypeUnknown = Error.Validation("Vehicle.BodyTypeUnknown", "The body type is unknown. See GET /api/vehicle-types.");

    public static readonly Error CodeInvalid = Error.Validation("Vehicle.CodeInvalid", "A code in the request is not valid.");

    public static readonly Error StatusInvalid = Error.Validation("Vehicle.StatusInvalid", "The vehicle status must be ACTIVE, INACTIVE or DECOMMISSIONED.");

    public static readonly Error PartyTypeInvalid = Error.Validation("Party.TypeInvalid", "The party type must be USER or ORGANIZATION, with the matching id.");

    public static readonly Error OwnerOrganizationNotAllowed = Error.Forbidden("Vehicle.OwnerOrganizationNotAllowed", "You can only register vehicles for yourself or for an active organization in which you may manage ownership (OWNER or ADMIN).");

    public static readonly Error PartyNotFound = Error.Validation("Party.NotFound", "The user or organization does not exist or is not active.");

    public static readonly Error OwnershipNotFound = Error.NotFound("Ownership.NotFound", "The ownership record was not found for this vehicle.");

    public static readonly Error NoVerifiedOwner = Error.NotFound("Ownership.NoVerifiedOwner", "The vehicle has no verified owner yet.");

    public static readonly Error AgreementNotFound = Error.NotFound("Agreement.NotFound", "The operating agreement was not found.");

    public static readonly Error AgreementStatusInvalid = Error.Validation("Agreement.StatusInvalid", "The agreement status filter must be DRAFT, PENDING_VERIFICATION, ACTIVE, EXPIRED, TERMINATED or REJECTED.");

    public static readonly Error AgreementTypeInvalid = Error.Validation("Agreement.TypeInvalid", "The agreement type must be OWNER_OPERATED, LEASE, AFFILIATION or SERVICE_CONTRACT.");

    public static readonly Error InspectionNotFound = Error.NotFound("Inspection.NotFound", "The inspection was not found for this vehicle.");

    public static readonly Error NoApprovedInspection = Error.NotFound("Inspection.NoneApproved", "The vehicle has no approved inspection.");

    public static readonly Error InspectionStatusInvalid = Error.Validation("Inspection.StatusInvalid", "The inspection status must be PASSED or FAILED.");

    public static readonly Error DocumentNotFound = Error.NotFound("Document.NotFound", "The document was not found.");

    public static readonly Error DocumentTypeInvalid = Error.Validation("Document.TypeInvalid", "The document type must be one of VEHICLE_REGISTRATION, VEHICLE_INSURANCE, OWNERSHIP_PROOF, OPERATING_AGREEMENT, INSPECTION_CERTIFICATE or OTHER.");

    public static readonly Error DocumentStatusInvalid = Error.Validation("Document.StatusInvalid", "The document status filter must be PENDING_UPLOAD, UPLOADED, PENDING_VERIFICATION, VERIFIED, REJECTED or ARCHIVED.");

    public static readonly Error DocumentNotUsable = Error.Validation("Document.NotUsable", "The referenced document must belong to this vehicle, have a matching type and not be rejected or archived.");

    public static readonly Error SelfVerification = Error.Forbidden("Verification.SelfVerification", "You cannot verify a request that you or an organization you belong to submitted or is party to.");

    public static readonly Error ReasonRequired = Error.Validation("Verification.ReasonRequired", "A reason of at most 500 characters is required.");

    public static Error Validation(ValidationFailure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return Error.Validation(failure.Code, failure.Message);
    }
}
