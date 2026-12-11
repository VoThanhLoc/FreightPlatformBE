using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;

namespace Drivers.UnitTests.Support;

/// <summary>Fixed time and ready-made drivers for domain tests.</summary>
internal static class DriverBuilder
{
    public static readonly DateTimeOffset Now = new(2026, 6, 15, 8, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);
    public static readonly Guid Reviewer = Guid.CreateVersion7();

    public static readonly IReadOnlyDictionary<Guid, LicenseClass> Classes = LicenseClassCatalog.All.ToDictionary(c => c.Id);

    public static LicenseClass Class(string code) => LicenseClassCatalog.ByCode(code);

    public static Driver NewDriver(Guid? userId = null) => Driver.Register(userId ?? Guid.CreateVersion7(), 2015, "Ho Chi Minh City", Now);

    /// <summary>Records a licence of <paramref name="classCode"/> as a draft.</summary>
    public static DriverLicense Draft(Driver driver, string classCode = "C", string number = "790123456789", DateOnly? issuedOn = null, DateOnly? expiresOn = null) =>
        driver.AddLicense(Class(classCode), number, issuedOn ?? Today.AddYears(-2), expiresOn ?? Today.AddYears(3), "Department of Transport", null, Now);

    /// <summary>Records, submits and verifies a licence of <paramref name="classCode"/>.</summary>
    public static DriverLicense Verified(Driver driver, string classCode = "C", string number = "790123456789", DateOnly? issuedOn = null, DateOnly? expiresOn = null)
    {
        var license = Draft(driver, classCode, number, issuedOn, expiresOn);
        driver.SubmitLicense(license.Id, Now);
        return driver.VerifyLicense(license.Id, Reviewer, Now);
    }

    public static Driver DriverWith(string classCode = "C")
    {
        var driver = NewDriver();
        Verified(driver, classCode);
        return driver;
    }

    public static VehicleProfile Truck(decimal grossWeight = 15_000m) => new("TRUCK", grossWeight, false, null, null);

    public static VehicleProfile WithTrailer(decimal grossWeight, decimal? trailerWeight, string trailerType = "FULL_TRAILER") => new("TRUCK", grossWeight, true, trailerType, trailerWeight);

    public static VehicleProfile Tractor() => new("TRACTOR", 24_000m, true, "SEMI_TRAILER", 30_000m);
}
