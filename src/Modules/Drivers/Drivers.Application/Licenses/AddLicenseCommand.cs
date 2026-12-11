namespace Drivers.Application.Licenses;

public sealed record AddLicenseCommand(Guid DriverId, string? LicenseClass, string? LicenseNumber, DateOnly IssuedOn, DateOnly? ExpiresOn, string? IssuingAuthority, Guid? DocumentId);
