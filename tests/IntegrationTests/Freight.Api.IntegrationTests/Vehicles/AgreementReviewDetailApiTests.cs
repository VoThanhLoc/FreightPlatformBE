using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// <c>GET /api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}</c> over HTTP and real
/// SQL Server: <c>PLATFORM_ADMIN</c> only, no relation to the vehicle or the agreement needed, the queue entry's shape in
/// any status, and the same not-found rules as verify and reject. Portal authorization is unchanged.
/// </summary>
public sealed class AgreementReviewDetailApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private const string Platform = "/api/platform/vehicle-verifications";

    [SqlServerFact]
    public async Task A_platform_admin_without_vehicle_access_or_party_role_reads_the_agreement_and_its_review_outcome()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var (vehicleId, agreementId, owner, operatorUser) = await PendingAgreementAsync(admin);

        // The admin has no relation: every portal read of the vehicle and the agreement stays 404.
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", admin)).StatusCode);
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", admin)).StatusCode);

        // The detail equals the queue entry.
        var detail = await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), admin);
        var queue = await db.SendOkAsync(HttpMethod.Get, $"{Platform}/operating-agreements?pageSize=100", admin);
        var queued = queue.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("item").GetProperty("id").GetGuid() == agreementId);
        Assert.Equal(queued.GetRawText(), detail.GetRawText());

        var vehicle = await db.SendOkAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", owner);
        Assert.Equal(vehicleId, detail.GetProperty("vehicleId").GetGuid());
        Assert.Equal(vehicle.GetProperty("vehicleCode").GetString(), detail.GetProperty("vehicleCode").GetString());
        Assert.Equal(vehicle.GetProperty("licensePlate").GetString(), detail.GetProperty("licensePlate").GetString());
        var item = detail.GetProperty("item");
        Assert.Equal((agreementId, vehicleId, "PENDING_VERIFICATION", "SERVICE_CONTRACT"), (item.GetProperty("id").GetGuid(), item.GetProperty("vehicleId").GetGuid(), item.GetProperty("status").GetString(), item.GetProperty("agreementType").GetString()));
        Assert.Equal((owner.Id, operatorUser.Id), (item.GetProperty("ownerUserId").GetGuid(), item.GetProperty("operatorUserId").GetGuid()));
        Assert.False(item.GetProperty("canTerminate").GetBoolean());

        // Verify is unchanged; the detail then reports ACTIVE although the queue no longer lists it.
        var verified = await db.SendOkAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/verify", admin);
        var afterVerify = (await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), admin)).GetProperty("item");
        Assert.Equal(("ACTIVE", admin.Id), (afterVerify.GetProperty("status").GetString(), afterVerify.GetProperty("verifiedByUserId").GetGuid()));
        Assert.Equal(verified.GetProperty("verifiedAt").GetDateTimeOffset(), afterVerify.GetProperty("verifiedAt").GetDateTimeOffset());
        var queueAfter = await db.SendOkAsync(HttpMethod.Get, $"{Platform}/operating-agreements?pageSize=100", admin);
        Assert.DoesNotContain(queueAfter.GetProperty("items").EnumerateArray(), i => i.GetProperty("item").GetProperty("id").GetGuid() == agreementId);

        // Reject is unchanged too; the detail reports REJECTED with the reason.
        var (otherVehicleId, rejectedId, _, _) = await PendingAgreementAsync(admin);
        await db.SendOkAsync(HttpMethod.Post, $"{Detail(otherVehicleId, rejectedId)}/reject", admin, new { reason = "Contract missing." });
        var afterReject = (await db.SendOkAsync(HttpMethod.Get, Detail(otherVehicleId, rejectedId), admin)).GetProperty("item");
        Assert.Equal(("REJECTED", "Contract missing."), (afterReject.GetProperty("status").GetString(), afterReject.GetProperty("rejectionReason").GetString()));

        // Still no portal access after reviewing.
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", admin)).StatusCode);
    }

    [SqlServerFact]
    public async Task Only_platform_admins_get_the_detail_and_others_cannot_tell_whether_it_exists()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var (vehicleId, agreementId, owner, operatorUser) = await PendingAgreementAsync(admin);
        var unrelated = await db.SignUpAsync();
        var unknown = Guid.CreateVersion7();

        // Agreement parties keep their portal read, but not the platform detail.
        await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", owner);
        await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", operatorUser);
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", unrelated)).StatusCode);

        foreach (var user in new[] { owner, operatorUser, unrelated })
        {
            foreach (var path in new[] { Detail(vehicleId, agreementId), Detail(vehicleId, unknown), Detail(unknown, unknown) })
            {
                Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, path, user)).StatusCode);
            }
        }

        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, Detail(vehicleId, agreementId), user: null)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, Detail(unknown, unknown), user: null)).StatusCode);
    }

    [SqlServerFact]
    public async Task Unknown_mismatched_and_malformed_ids_follow_the_verify_and_reject_conventions()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var (vehicleId, agreementId, _, _) = await PendingAgreementAsync(admin);
        var (otherVehicleId, otherAgreementId, _, _) = await PendingAgreementAsync(admin);

        await AssertErrorAsync(HttpMethod.Get, Detail(Guid.CreateVersion7(), agreementId), admin, 404, "Vehicle.NotFound");
        await AssertErrorAsync(HttpMethod.Get, Detail(vehicleId, Guid.CreateVersion7()), admin, 404, "Agreement.NotFound");

        // An agreement of another vehicle is not found under this one, exactly as verify and reject answer.
        await AssertErrorAsync(HttpMethod.Get, Detail(vehicleId, otherAgreementId), admin, 404, "Agreement.NotFound");
        await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, otherAgreementId)}/verify", admin, 404, "Agreement.NotFound");
        await AssertErrorAsync(HttpMethod.Post, $"{Detail(otherVehicleId, agreementId)}/reject", admin, 404, "Agreement.NotFound", new { reason = "No." });

        // Malformed ids do not match the route: 404 ProblemDetails without an error code, like every other guid route.
        foreach (var path in new[] { $"{Platform}/vehicles/not-a-guid/operating-agreements/{agreementId}", $"{Platform}/vehicles/{vehicleId}/operating-agreements/not-a-guid" })
        {
            var response = await db.SendAsync(HttpMethod.Get, path, admin);
            Assert.Equal(404, (int)response.StatusCode);
            Assert.Null(await ErrorCodeAsync(response));
        }

        // Nothing above changed either agreement.
        foreach (var (v, a) in new[] { (vehicleId, agreementId), (otherVehicleId, otherAgreementId) })
        {
            Assert.Equal("PENDING_VERIFICATION", (await db.SendOkAsync(HttpMethod.Get, Detail(v, a), admin)).GetProperty("item").GetProperty("status").GetString());
        }
    }

    [SqlServerFact]
    public async Task An_admin_who_is_party_to_the_agreement_may_read_it_but_still_may_not_verify_it()
    {
        var reviewer = await db.SignUpPlatformAdminAsync();
        var partyAdmin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, reviewer);
        var agreementId = await SubmittedAgreementAsync(vehicleId, owner, partyAdmin);

        var detail = await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), partyAdmin);
        Assert.Equal(partyAdmin.Id, detail.GetProperty("item").GetProperty("operatorUserId").GetGuid());
        Assert.True(detail.GetProperty("item").GetProperty("canTerminate").GetBoolean());
        await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/verify", partyAdmin, 403, "Verification.SelfVerification");
        Assert.Equal("PENDING_VERIFICATION", (await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), reviewer)).GetProperty("item").GetProperty("status").GetString());
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static string Detail(Guid vehicleId, Guid agreementId) => $"{Platform}/vehicles/{vehicleId}/operating-agreements/{agreementId}";

    /// <summary>A verified vehicle of a new user with a submitted service contract to another new user.</summary>
    private async Task<(Guid VehicleId, Guid AgreementId, TestUser Owner, TestUser Operator)> PendingAgreementAsync(TestUser admin)
    {
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        return (vehicleId, await SubmittedAgreementAsync(vehicleId, owner, operatorUser), owner, operatorUser);
    }

    private async Task<Guid> SubmittedAgreementAsync(Guid vehicleId, TestUser owner, TestUser operatorUser)
    {
        var created = await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }, 201);
        var agreementId = created.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        return agreementId;
    }

    private async Task AssertErrorAsync(HttpMethod method, string path, TestUser user, int status, string code, object? body = null)
    {
        var response = await db.SendAsync(method, path, user, body);
        Assert.Equal((status, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
    }
}
