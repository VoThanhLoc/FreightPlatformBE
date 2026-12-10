using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>End-to-end Vehicles API over real SQL Server: workflow, authorization isolation and concurrency.</summary>
public sealed class VehiclesApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private static readonly string Today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    [SqlServerFact]
    public async Task A_vehicle_becomes_eligible_only_after_platform_verification_of_ownership_agreement_and_inspection()
    {
        var owner = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVehicleAsync(owner);
        var requirements = new { vehicleTypeCodes = new[] { "TRUCK" }, minPayloadCapacity = 5000m };

        var before = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/eligibility-checks", owner, requirements);
        Assert.Equal("INELIGIBLE", before.GetProperty("outcome").GetString());
        Assert.Equal(
            ["OWNERSHIP_NOT_VERIFIED", "OWNERSHIP_PENDING_VERIFICATION", "NO_ACTIVE_OPERATING_AGREEMENT", "NO_APPROVED_INSPECTION"],
            before.GetProperty("reasons").EnumerateArray().Select(r => r.GetProperty("code").GetString()));

        var claimId = (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/ownerships", owner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var verified = await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{claimId}/verify", admin);
        Assert.Equal(admin.Id, verified.GetProperty("verifiedByUserId").GetGuid());

        var agreement = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner, new { agreementType = "OWNER_OPERATED", startDate = Today }, 201);
        var agreementId = agreement.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/submit", owner);
        Assert.Equal("ACTIVE", (await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin)).GetProperty("status").GetString());

        var inspectedAt = DateTimeOffset.UtcNow.AddDays(-2);
        var inspection = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/inspections", owner,
            new { inspectionNumber = "KD-2026-001", inspectionCenter = "Centre 50-03V", inspectedAt, status = "PASSED", validFrom = inspectedAt, expiresAt = inspectedAt.AddDays(40) }, 201);
        var inspectionId = inspection.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/inspections/{inspectionId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/inspections/{inspectionId}/approve", admin);

        var after = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/eligibility-checks", owner, requirements);
        Assert.Equal("ELIGIBLE", after.GetProperty("outcome").GetString());
        Assert.True((await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/inspections/current", owner)).GetProperty("isValid").GetBoolean());

        // The approval scheduled one expiry reminder, due 15 days before expiry, in the same transaction.
        Assert.Equal(["PENDING|INSPECTION_EXPIRING"], await db.QueryAsync("SELECT CONCAT(Status, '|', ReminderType) FROM [vehicles].[InspectionExpiryReminders] WHERE InspectionId = @id", ("@id", inspectionId)));
        Assert.Equal(["1296000"], await db.QueryAsync("SELECT DATEDIFF(second, DueAt, InspectionExpiresAt) FROM [vehicles].[InspectionExpiryReminders] WHERE InspectionId = @id", ("@id", inspectionId)));
        Assert.Contains("INSPECTION_APPROVED", await db.QueryAsync("SELECT Action FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id", ("@id", vehicleId)));
    }

    [SqlServerFact]
    public async Task Verification_endpoints_need_authentication_and_the_platform_admin_role()
    {
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVehicleAsync(owner);
        var claimId = (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/ownerships", owner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var path = $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{claimId}/verify";

        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Post, path, null)).StatusCode);
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Post, path, owner)).StatusCode);
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, "/api/platform/vehicle-verifications/ownerships", owner)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", null)).StatusCode);

        // A platform admin cannot verify their own claim.
        var adminOwner = await db.SignUpPlatformAdminAsync();
        var ownVehicle = await db.RegisterVehicleAsync(adminOwner);
        var ownClaim = (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{ownVehicle}/ownerships", adminOwner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var self = await db.SendAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{ownVehicle}/ownerships/{ownClaim}/verify", adminOwner);
        Assert.Equal(403, (int)self.StatusCode);
        Assert.Equal("Verification.SelfVerification", await ErrorCodeAsync(self));

        // Verification is not a back door: PLATFORM_ADMIN gets no party access to other people's vehicles.
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", adminOwner)).StatusCode);
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/documents", adminOwner)).StatusCode);
    }

    [SqlServerFact]
    public async Task Another_organization_cannot_reach_a_vehicle_by_changing_ids_in_the_url()
    {
        var ownerA = await db.SignUpAsync();
        var organizationA = await db.Inner.CreateOrganizationAsync(ownerA);
        var ownerB = await db.SignUpAsync();
        await db.Inner.CreateOrganizationAsync(ownerB);
        var vehicleId = await db.RegisterVehicleAsync(ownerA, organizationA);
        var document = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/documents", ownerA,
            new { documentType = "VEHICLE_REGISTRATION", originalFileName = "reg.pdf", contentType = "application/pdf", fileSize = 4096 }, 201);
        var documentId = document.GetProperty("id").GetGuid();

        foreach (var path in new[]
                 {
                     $"/api/vehicles/{vehicleId}", $"/api/vehicles/{vehicleId}/ownerships", $"/api/vehicles/{vehicleId}/ownerships/current",
                     $"/api/vehicles/{vehicleId}/operating-agreements", $"/api/vehicles/{vehicleId}/documents", $"/api/vehicles/{vehicleId}/documents/{documentId}",
                     $"/api/vehicles/{vehicleId}/inspections", $"/api/vehicles/{vehicleId}/inspections/current",
                 })
        {
            Assert.True(404 == (int)(await db.SendAsync(HttpMethod.Get, path, ownerB)).StatusCode, path);
        }

        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Put, $"/api/vehicles/{vehicleId}", ownerB, new { specification = Specification() })).StatusCode);
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", ownerB, new { status = "INACTIVE" })).StatusCode);

        // Registering a vehicle for someone else's organization is refused.
        var foreign = await db.SendAsync(HttpMethod.Post, "/api/vehicles", ownerB, new { licensePlate = NewPlate(), specification = Specification(), ownerType = "ORGANIZATION", ownerOrganizationId = organizationA, ownershipStartDate = "2025-06-01" });
        Assert.Equal(403, (int)foreign.StatusCode);
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicles", ownerB)).GetProperty("totalCount").GetInt32());

        // Responses never carry internal storage keys or row versions.
        Assert.False(document.TryGetProperty("fileStorageKey", out _));
        Assert.Equal("PENDING_UPLOAD", document.GetProperty("status").GetString());
        var vehicle = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", ownerA);
        Assert.False(vehicle.TryGetProperty("rowVersion", out _));
    }

    [SqlServerFact]
    public async Task An_operating_organization_sees_road_documents_only_and_gains_no_ownership_rights()
    {
        var owner = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);
        var (dispatcher, _) = await db.Inner.AddMemberAsync(carrier, carrierOwner, "DISPATCHER");

        await RegisterDocumentAsync(owner, vehicleId, "VEHICLE_INSURANCE");
        var proof = await RegisterDocumentAsync(owner, vehicleId, "OWNERSHIP_PROOF");

        var agreement = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner,
            new { agreementType = "LEASE", operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate = Today }, 201);
        var agreementId = agreement.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);

        Assert.Equal("OPERATOR", (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", dispatcher)).GetProperty("relation").GetString());
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/documents", dispatcher)).StatusCode);

        var documents = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/documents", carrierOwner);
        Assert.Equal(["VEHICLE_INSURANCE"], documents.GetProperty("items").EnumerateArray().Select(d => d.GetProperty("documentType").GetString()));
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}/documents/{proof}", carrierOwner)).StatusCode);
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", carrierOwner,
            new { newOwnerType = "ORGANIZATION", newOwnerOrganizationId = carrier, transferDate = Today })).StatusCode);
        Assert.Equal(1, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?role=OPERATOR", carrierOwner)).GetProperty("totalCount").GetInt32());
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?role=OWNER", carrierOwner)).GetProperty("totalCount").GetInt32());

        // The operator may end its own agreement and then loses access.
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/terminate", carrierOwner, new { reason = "Contract ended." });
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", dispatcher)).StatusCode);
    }

    [SqlServerFact]
    public async Task After_a_verified_transfer_the_previous_owners_operator_loses_access_and_listing()
    {
        var seller = await db.SignUpAsync();
        var buyer = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(seller, admin);
        var lease = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", seller,
            new { agreementType = "LEASE", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = "2025-07-01" }, 201);
        var leaseId = lease.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{leaseId}/submit", seller);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{leaseId}/verify", admin);
        Assert.Equal(1, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicles", operatorUser)).GetProperty("totalCount").GetInt32());

        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", seller,
            new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        // The SQL listing and the per-vehicle check agree: a previous owner's agreement authorizes nothing.
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicles", operatorUser)).GetProperty("totalCount").GetInt32());
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", operatorUser)).StatusCode);
        Assert.Equal("MANAGER", (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", buyer)).GetProperty("relation").GetString());
        var eligibility = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/eligibility-checks", buyer, new { });
        Assert.Equal("INELIGIBLE", eligibility.GetProperty("outcome").GetString());
        Assert.Contains("OPERATING_AGREEMENT_OWNER_CHANGED", eligibility.GetProperty("reasons").EnumerateArray().Select(r => r.GetProperty("code").GetString()));
    }

    [SqlServerFact]
    public async Task Concurrent_verification_of_two_conflicting_agreements_activates_at_most_one()
    {
        var owner = await db.SignUpAsync();
        var admin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var agreementIds = new List<Guid>();
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var operatorUser = await db.SignUpAsync();
            var created = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner,
                new { agreementType = "LEASE", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }, 201);
            var id = created.GetProperty("id").GetGuid();
            await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{id}/submit", owner);
            agreementIds.Add(id);
        }

        var responses = await Task.WhenAll(agreementIds.Select(id =>
            db.SendAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{id}/verify", admin)));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 200));
        Assert.Contains((int)responses.Single(r => (int)r.StatusCode != 200).StatusCode, new[] { 409, 422 });
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleOperatingAgreements] WHERE VehicleId = @id AND Status = 'ACTIVE'", ("@id", vehicleId)));
    }

    private async Task<Guid> RegisterDocumentAsync(Freight.Api.IntegrationTests.Organizations.TestUser user, Guid vehicleId, string type)
    {
        var json = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/documents", user,
            new { documentType = type, originalFileName = "scan.pdf", contentType = "application/pdf", fileSize = 2048 }, 201);
        return json.GetProperty("id").GetGuid();
    }
}
