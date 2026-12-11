namespace Drivers.Domain.Documents;

/// <summary>Codes <c>DRIVING_LICENSE</c>, <c>HEALTH_CERTIFICATE</c>, <c>IDENTITY_CARD</c>, <c>OTHER</c>.</summary>
public enum DriverDocumentType
{
    DrivingLicense = 1,
    HealthCertificate = 2,
    IdentityCard = 3,
    Other = 99,
}
