using Drivers.Domain.Common;
using Drivers.Domain.LicenseClasses;

namespace Drivers.Application.Licenses;

/// <summary>A licence class and what it allows (weights in kg; null = no limit).</summary>
public sealed record LicenseClassDto(
    string Code,
    string Name,
    string Regime,
    decimal? MaxVehicleGrossWeight,
    decimal? MaxTrailerGrossWeight,
    bool AllowsSemiTrailer,
    bool HasExpiry,
    bool IsActive)
{
    public static LicenseClassDto From(LicenseClass licenseClass)
    {
        ArgumentNullException.ThrowIfNull(licenseClass);
        return new LicenseClassDto(
            licenseClass.Code, licenseClass.Name, EnumCode.ToCode(licenseClass.Regime), licenseClass.MaxVehicleGrossWeight, licenseClass.MaxTrailerGrossWeight,
            licenseClass.AllowsSemiTrailer, licenseClass.HasExpiry, licenseClass.IsActive);
    }
}
