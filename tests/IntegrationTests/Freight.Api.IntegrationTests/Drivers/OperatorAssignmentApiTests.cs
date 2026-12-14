using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Drivers;

/// <summary>
/// An operator organization assigning its own drivers to another party's vehicle, end to end over SQL Server: only an
/// operating agreement in effect today and granted by the current verified owner makes it an operator
/// (<c>Vehicles.Contracts.IVehicleDirectory</c>). A future-dated, expired, terminated or previous-owner agreement does not.
/// </summary>
public sealed class OperatorAssignmentApiTests(DriversDatabaseFixture db) : IClassFixture<DriversDatabaseFixture>
{
    private const string SqlToday = "CAST(SYSUTCDATETIME() AS date)";

    [SqlServerFact]
    public async Task An_operator_assigns_drivers_only_while_its_agreement_is_in_effect()
    {
        var (admin, owner, ownerOrganization, carrierOwner, carrier, driverId) = await SetUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var startDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var leaseId = await ActiveAgreementAsync(vehicleId, owner, admin, "LEASE", carrier, startDate);

        // ACTIVE but not started: the carrier is not yet an operator.
        await AssertNotOperatorAsync(carrierOwner, driverId, vehicleId, carrier);
        await AssertErrorAsync(HttpMethod.Post, "/api/driver-assignments", carrierOwner, DriversDatabaseFixture.Assignment(driverId, vehicleId, carrier), 404, "Vehicle.NotFound");

        // In effect from today: eligibility is evaluated and the assignment is created.
        await SetDatesAsync(leaseId, SqlToday, null);
        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/eligibility-checks", carrierOwner, new { organizationId = carrier, vehicleId });
        var assignment = await db.SendOkAsync(HttpMethod.Post, "/api/driver-assignments", carrierOwner, DriversDatabaseFixture.Assignment(driverId, vehicleId, carrier), 201);

        // Ended yesterday: no longer an operator. The existing assignment is not ended by Vehicles (documented: dispatch
        // must re-check eligibility), and that re-check now refuses the vehicle.
        await SetDatesAsync(leaseId, $"DATEADD(day, -3, {SqlToday})", $"DATEADD(day, -1, {SqlToday})");
        await AssertNotOperatorAsync(carrierOwner, driverId, vehicleId, carrier);
        var existing = await db.SendOkAsync(HttpMethod.Get, $"/api/driver-assignments/{assignment.GetProperty("id").GetGuid()}", carrierOwner);
        Assert.Equal("ACTIVE", existing.GetProperty("status").GetString());
    }

    [SqlServerFact]
    public async Task Terminated_and_previous_owner_agreements_make_no_operator()
    {
        var (admin, owner, ownerOrganization, carrierOwner, carrier, driverId) = await SetUpAsync();

        // Terminated by the operator itself.
        var terminatedVehicle = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var contractId = await ActiveAgreementAsync(terminatedVehicle, owner, admin, "SERVICE_CONTRACT", carrier, Today);
        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/eligibility-checks", carrierOwner, new { organizationId = carrier, vehicleId = terminatedVehicle });
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{terminatedVehicle}/operating-agreements/{contractId}/terminate", carrierOwner, new { reason = "Contract ended." });
        await AssertNotOperatorAsync(carrierOwner, driverId, terminatedVehicle, carrier);

        // Granted by an owner who has since sold the vehicle: still ACTIVE on record, authorizes nothing.
        var soldVehicle = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var leaseId = await ActiveAgreementAsync(soldVehicle, owner, admin, "LEASE", carrier, Today);
        await db.SendOkAsync(HttpMethod.Post, $"/api/drivers/{driverId}/eligibility-checks", carrierOwner, new { organizationId = carrier, vehicleId = soldVehicle });
        var buyer = await db.SignUpAsync();
        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{soldVehicle}/ownerships/transfers", owner, new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{soldVehicle}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        await AssertNotOperatorAsync(carrierOwner, driverId, soldVehicle, carrier);
        await AssertErrorAsync(HttpMethod.Post, "/api/driver-assignments", carrierOwner, DriversDatabaseFixture.Assignment(driverId, soldVehicle, carrier), 404, "Vehicle.NotFound");
        Assert.Equal("ACTIVE", (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{soldVehicle}/operating-agreements/{leaseId}", carrierOwner)).GetProperty("status").GetString());
    }

    /// <summary>A vehicle-owning organization and a carrier organization with one affiliated, licensed driver.</summary>
    private async Task<(TestUser Admin, TestUser Owner, Guid OwnerOrganization, TestUser CarrierOwner, Guid Carrier, Guid DriverId)> SetUpAsync()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var ownerOrganization = await db.CreateOrganizationAsync(owner);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.CreateOrganizationAsync(carrierOwner);
        var (_, driverId, _) = await db.AddAffiliatedDriverAsync(carrier, carrierOwner, admin);
        return (admin, owner, ownerOrganization, carrierOwner, carrier, driverId);
    }

    private async Task<Guid> ActiveAgreementAsync(Guid vehicleId, TestUser owner, TestUser admin, string type, Guid carrier, string startDate)
    {
        var agreements = $"/api/vehicles/{vehicleId}/operating-agreements";
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, agreements, owner,
            new { agreementType = type, operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate }, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{agreements}/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        return agreementId;
    }

    private Task<int> SetDatesAsync(Guid agreementId, string start, string? end) =>
        db.ExecuteSqlAsync($"UPDATE [vehicles].[VehicleOperatingAgreements] SET StartDate = {start}, EndDate = {end ?? "NULL"} WHERE Id = @id", ("@id", agreementId));

    private Task AssertNotOperatorAsync(TestUser user, Guid driverId, Guid vehicleId, Guid carrier) =>
        AssertErrorAsync(HttpMethod.Post, $"/api/drivers/{driverId}/eligibility-checks", user, new { organizationId = carrier, vehicleId }, 404, "Vehicle.NotFound");

    private async Task AssertErrorAsync(HttpMethod method, string path, TestUser user, object body, int status, string code)
    {
        var response = await db.SendAsync(method, path, user, body);
        Assert.Equal((status, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
    }
}
