using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>The Drivers API end to end against SQL Server: workflow, organization isolation, platform-only review, no leaks.</summary>
public sealed class DriversApiTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    [SqlServerFact]
    public async Task Organization_affiliates_a_driver_member_assigns_them_and_sees_the_licence_masked()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, org);
        var (driverUser, driverId, affiliationId) = await db.AddAffiliatedDriverAsync(org, owner, admin);
        var (dispatcher, _) = await db.AddMemberAsync(org, owner, "DISPATCHER");

        var eligibility = await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/eligibility-checks", dispatcher, new { organizationId = org, vehicleId });
        Assert.Equal("ELIGIBLE", eligibility.GetProperty("outcome").GetString());

        var assignment = await db.SendOkAsync(HttpMethod.Post, "/api/driver-assignments", dispatcher, DriversDatabaseFixture.Assignment(driverId, vehicleId, org), 201);
        Assert.Equal("ACTIVE", assignment.GetProperty("status").GetString());

        var full = (await db.SendOkAsync(HttpMethod.Get, $"/api/drivers/{driverId}/licenses", driverUser)).GetProperty("items")[0].GetProperty("licenseNumber").GetString()!;
        var masked = (await db.SendOkAsync(HttpMethod.Get, $"/api/drivers/{driverId}/licenses", dispatcher)).GetProperty("items")[0].GetProperty("licenseNumber").GetString()!;
        Assert.DoesNotContain(full, masked, StringComparison.Ordinal);
        Assert.EndsWith(full[^4..], masked, StringComparison.Ordinal);

        // Terminating the affiliation ends the assignment; the history stays.
        await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{org}/driver-affiliations/{affiliationId}/terminate", owner, new { reason = "Contract ended" });
        var ended = await db.SendOkAsync(HttpMethod.Get, $"/api/driver-assignments/{assignment.GetProperty("id").GetGuid()}", dispatcher);
        Assert.Equal("ENDED", ended.GetProperty("status").GetString());
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/drivers/{driverId}", dispatcher)).StatusCode);

        // The licence number never reaches the logs.
        Assert.DoesNotContain(db.Factory.Logs.Entries, e => e.Message.Contains(full, StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task Another_organization_cannot_reach_a_driver_or_its_records_by_changing_ids()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var ownerA = await db.SignUpAsync();
        var orgA = await db.CreateOrganizationAsync(ownerA);
        var vehicleA = await db.RegisterVerifiedVehicleAsync(ownerA, admin, orgA);
        var (_, driverId, affiliationId) = await db.AddAffiliatedDriverAsync(orgA, ownerA, admin);
        var assignment = await db.SendOkAsync(HttpMethod.Post, "/api/driver-assignments", ownerA, DriversDatabaseFixture.Assignment(driverId, vehicleA, orgA), 201);
        var licenseId = (await db.SendOkAsync(HttpMethod.Get, $"/api/drivers/{driverId}/licenses", ownerA)).GetProperty("items")[0].GetProperty("id").GetGuid();

        var ownerB = await db.SignUpAsync();
        var orgB = await db.CreateOrganizationAsync(ownerB);
        foreach (var path in new[]
        {
            $"/api/drivers/{driverId}",
            $"/api/drivers/{driverId}/licenses",
            $"/api/drivers/{driverId}/licenses/{licenseId}",
            $"/api/drivers/{driverId}/documents",
            $"/api/organizations/{orgA}/driver-affiliations",
            $"/api/organizations/{orgB}/driver-affiliations/{affiliationId}",
            $"/api/driver-assignments/{assignment.GetProperty("id").GetGuid()}",
        })
        {
            Assert.True(404 == (int)(await db.SendAsync(HttpMethod.Get, path, ownerB)).StatusCode, path);
        }

        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Post, $"/api/organizations/{orgB}/driver-affiliations/{affiliationId}/terminate", ownerB, new { reason = "x" })).StatusCode);
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Post, "/api/driver-assignments", ownerB, DriversDatabaseFixture.Assignment(driverId, vehicleA, orgA))).StatusCode);
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/driver-assignments", ownerB)).GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/drivers", ownerB)).GetProperty("totalCount").GetInt32());

        // A platform operator is not an organization member: no driver access outside the verification endpoints.
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/drivers/{driverId}", admin)).StatusCode);
    }

    [SqlServerFact]
    public async Task Verification_endpoints_need_authentication_and_the_platform_admin_role_and_drivers_cannot_self_verify()
    {
        var user = await db.SignUpAsync();
        var driverId = await db.CreateDriverAsync(user);
        var license = await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/licenses", user, new
        {
            licenseClass = "C",
            licenseNumber = DriversDatabaseFixture.NewLicenseNumber(),
            issuedOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1),
            expiresOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(4),
        }, 201);
        var verify = $"/api/platform/driver-verifications/drivers/{driverId}/licenses/{license.GetProperty("id").GetGuid()}/verify";

        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Post, verify, null)).StatusCode);
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Post, verify, user)).StatusCode);
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, "/api/platform/driver-verifications/licenses", user)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, "/api/drivers/me", null)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, "/api/license-classes", null)).StatusCode);

        // Verifying a draft is a business-rule failure (422), not a success.
        var admin = await db.SignUpPlatformAdminAsync();
        Assert.Equal(422, (int)(await db.SendAsync(HttpMethod.Post, verify, admin)).StatusCode);
    }

    [SqlServerFact]
    public async Task Affiliation_requires_the_driver_role_membership_and_errors_use_problem_details()
    {
        var owner = await db.SignUpAsync();
        var org = await db.CreateOrganizationAsync(owner);
        var outsider = await db.SignUpAsync();
        await db.CreateDriverAsync(outsider);

        var response = await db.SendAsync(HttpMethod.Post, $"/api/organizations/{org}/driver-affiliations", owner, new { driverUserId = outsider.Id, affiliationType = "EMPLOYEE" });
        Assert.Equal(422, (int)response.StatusCode);
        Assert.Equal("Affiliation.RequiresDriverMember", await ErrorCodeAsync(response));

        var (manager, _) = await db.AddMemberAsync(org, owner, "MANAGER");
        var forbidden = await db.SendAsync(HttpMethod.Post, $"/api/organizations/{org}/driver-affiliations", manager, new { driverUserId = outsider.Id, affiliationType = "EMPLOYEE" });
        Assert.Equal(403, (int)forbidden.StatusCode);

        var classes = await db.SendOkAsync(HttpMethod.Get, "/api/license-classes", owner);
        Assert.Equal(20, classes.GetArrayLength());
    }
}
