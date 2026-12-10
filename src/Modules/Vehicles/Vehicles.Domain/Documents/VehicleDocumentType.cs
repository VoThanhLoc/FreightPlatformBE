namespace Vehicles.Domain.Documents;

/// <summary>
/// Codes: <c>VEHICLE_REGISTRATION</c>, <c>VEHICLE_INSURANCE</c>, <c>OWNERSHIP_PROOF</c>, <c>OPERATING_AGREEMENT</c>,
/// <c>INSPECTION_CERTIFICATE</c>, <c>OTHER</c>.
/// </summary>
public enum VehicleDocumentType
{
    VehicleRegistration = 1,
    VehicleInsurance = 2,
    OwnershipProof = 3,
    OperatingAgreement = 4,
    InspectionCertificate = 5,
    Other = 99,
}
