using Drivers.Application.Abstractions;
using Drivers.Contracts;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Drivers.Domain.Eligibility;
using Drivers.Domain.LicenseClasses;
using Identity.Contracts;
using Organizations.Contracts;
using Vehicles.Contracts;

namespace Drivers.Application.Eligibility;

/// <summary>
/// Gathers the facts other modules hold (account status from Identity, organization status and the driver's DRIVER
/// membership from Organizations, the vehicle's facts from Vehicles) and applies <see cref="DriverEligibilityPolicy"/>.
/// Performs no caller authorization.
/// </summary>
public sealed class DriverEligibilityEvaluator(IUserDirectory users, IOrganizationDirectory organizations, ILicenseClassCatalog licenseClasses)
{
    /// <param name="vehicleNotFound">The request named a vehicle Vehicles does not know: reported as <c>VEHICLE_NOT_FOUND</c> (blocking).</param>
    public async Task<DriverEligibilityResult> EvaluateAsync(
        Driver driver, Guid? organizationId, VehicleFacts? vehicle, DateTimeOffset now, CancellationToken cancellationToken, bool vehicleNotFound = false)
    {
        ArgumentNullException.ThrowIfNull(driver);
        var account = await users.GetUserAsync(driver.UserId, cancellationToken);
        OrganizationFacts? organizationFacts = null;
        if (organizationId is { } orgId)
        {
            var organization = await organizations.GetOrganizationAsync(orgId, cancellationToken);
            var memberships = await organizations.ListActiveMembershipsAsync(driver.UserId, cancellationToken);
            organizationFacts = new OrganizationFacts(
                orgId,
                organization?.IsActive == true,
                memberships.Any(m => m.OrganizationId == orgId && m.RoleCodes.Contains(OrganizationRoleCodes.Driver)));
        }

        var profile = vehicle is null ? null : new VehicleProfile(vehicle.VehicleTypeCode, vehicle.DesignGrossWeight, vehicle.HasTrailer, vehicle.TrailerType, vehicle.TrailerGrossWeight);
        var classes = (await licenseClasses.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id);
        var assessment = DriverEligibilityPolicy.Evaluate(driver, new DriverEligibilityFacts(account?.IsActive == true, organizationFacts, profile, vehicleNotFound), classes, now);
        return new DriverEligibilityResult(
            driver.Id,
            EnumCode.ToCode(assessment.Outcome),
            assessment.Reasons.Select(r => new DriverEligibilityReasonInfo(r.Code, EnumCode.ToCode(r.Severity), r.Message)).ToList(),
            now);
    }
}
