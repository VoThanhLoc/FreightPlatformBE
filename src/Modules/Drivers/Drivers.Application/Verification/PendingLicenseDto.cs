using Drivers.Application.Licenses;

namespace Drivers.Application.Verification;

/// <summary>A licence record waiting for platform review, with the driver it belongs to.</summary>
public sealed record PendingLicenseDto(string DriverCode, Guid DriverUserId, string? DriverFullName, DriverLicenseDto License);
