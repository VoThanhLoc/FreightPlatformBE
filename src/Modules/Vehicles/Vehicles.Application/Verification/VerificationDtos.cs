namespace Vehicles.Application.Verification;

/// <summary>A record waiting for a platform operator's review, with the vehicle it belongs to.</summary>
public sealed record PendingVerificationDto<T>(Guid VehicleId, string VehicleCode, string LicensePlate, T Item);
