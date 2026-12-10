namespace Vehicles.Domain.Eligibility;

/// <summary>Stable reason codes returned by the eligibility check.</summary>
public static class EligibilityReasonCodes
{
    public const string VehicleNotActive = "VEHICLE_NOT_ACTIVE";
    public const string VehicleTypeInactive = "VEHICLE_TYPE_INACTIVE";
    public const string BodyTypeInactive = "BODY_TYPE_INACTIVE";
    public const string OwnershipNotVerified = "OWNERSHIP_NOT_VERIFIED";
    public const string OwnershipPendingVerification = "OWNERSHIP_PENDING_VERIFICATION";
    public const string NoActiveOperatingAgreement = "NO_ACTIVE_OPERATING_AGREEMENT";
    public const string OperatingAgreementPendingVerification = "OPERATING_AGREEMENT_PENDING_VERIFICATION";
    public const string OperatingAgreementOwnerChanged = "OPERATING_AGREEMENT_OWNER_CHANGED";
    public const string OperatorNotAuthorized = "OPERATOR_NOT_AUTHORIZED";
    public const string NoApprovedInspection = "NO_APPROVED_INSPECTION";
    public const string InspectionPendingVerification = "INSPECTION_PENDING_VERIFICATION";
    public const string InspectionFailed = "INSPECTION_FAILED";
    public const string InspectionExpired = "INSPECTION_EXPIRED";
    public const string InspectionNotYetValid = "INSPECTION_NOT_YET_VALID";
    public const string VehicleTypeNotAccepted = "VEHICLE_TYPE_NOT_ACCEPTED";
    public const string BodyTypeNotAccepted = "BODY_TYPE_NOT_ACCEPTED";
    public const string PayloadCapacityInsufficient = "PAYLOAD_CAPACITY_INSUFFICIENT";
    public const string GrossWeightExceedsLimit = "GROSS_WEIGHT_EXCEEDS_LIMIT";
    public const string VolumeInsufficient = "VOLUME_INSUFFICIENT";
    public const string VolumeUnknown = "VOLUME_UNKNOWN";
    public const string TrailerRequired = "TRAILER_REQUIRED";
    public const string TrailerTypeNotAccepted = "TRAILER_TYPE_NOT_ACCEPTED";
    public const string SpecialVehicleTypeRequired = "SPECIAL_VEHICLE_TYPE_REQUIRED";
}
