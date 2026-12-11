using Drivers.Domain.Common;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;

namespace Drivers.Application.Licenses;

/// <summary>
/// A licence record. <see cref="LicenseNumber"/> is complete for the driver and platform reviewers and masked
/// (<c>••••••••5678</c>) for organizations. <see cref="IsValidToday"/>: verified, issued and not expired.
/// </summary>
public sealed record DriverLicenseDto(
    Guid Id,
    Guid DriverId,
    string LicenseNumber,
    string LicenseClass,
    DateOnly IssuedOn,
    DateOnly? ExpiresOn,
    string? IssuingAuthority,
    Guid? DocumentId,
    string Status,
    bool IsValidToday,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? VerifiedAt,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static DriverLicenseDto From(DriverLicense license, LicenseClass licenseClass, bool showFullNumber, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(license);
        ArgumentNullException.ThrowIfNull(licenseClass);
        return new DriverLicenseDto(
            license.Id, license.DriverId, showFullNumber ? license.LicenseNumber : Domain.Licenses.LicenseNumber.Mask(license.LicenseNumber), licenseClass.Code,
            license.IssuedOn, license.ExpiresOn, license.IssuingAuthority, license.DocumentId, EnumCode.ToCode(license.Status), license.IsValidOn(today),
            license.SubmittedAt, license.VerifiedAt, license.RejectionReason, license.CreatedAt, license.UpdatedAt);
    }
}
