using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// The agreement actor ids over HTTP and real SQL Server: <c>createdByUserId</c> and <c>terminatedByUserId</c> are read
/// from the agreement's columns and reported identically by every agreement response, agree with the recorded history,
/// and come with no other change to the agreement contract or its authorization.
/// </summary>
public sealed class AgreementActorFieldsApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    /// <summary>The agreement response: the contract before this change, plus <c>createdByUserId</c> and <c>terminatedByUserId</c>.</summary>
    private static readonly string[] AgreementProperties =
    [
        "agreementDocumentId", "agreementType", "canTerminate", "createdAt", "createdByUserId", "endDate", "exclusiveRights", "id",
        "licensePlate", "operatorOrganizationId", "operatorType", "operatorUserId", "ownerOrganizationId", "ownerType", "ownerUserId",
        "rejectionReason", "startDate", "status", "submittedAt", "terminatedAt", "terminatedByUserId", "terminationReason", "updatedAt",
        "vehicleCode", "vehicleId", "verifiedAt", "verifiedByUserId",
    ];

    [SqlServerFact]
    public async Task Every_agreement_response_reports_the_creator_reviewer_and_terminator_from_the_agreement()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);

        var created = await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, Contract(operatorUser), 201);
        var agreementId = created.GetProperty("id").GetGuid();
        AssertActors(created, owner.Id, null, null);
        Assert.Equal(AgreementProperties, created.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        AssertActors(await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner), owner.Id, null, null);

        // Review queue and review detail: same actors, and the detail is still exactly the queue entry.
        var queued = (await db.SendOkAsync(HttpMethod.Get, "/api/platform/vehicle-verifications/operating-agreements?pageSize=100", admin))
            .GetProperty("items").EnumerateArray().Single(i => i.GetProperty("item").GetProperty("id").GetGuid() == agreementId);
        var detail = await db.SendOkAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{agreementId}", admin);
        Assert.Equal(queued.GetRawText(), detail.GetRawText());
        AssertActors(detail.GetProperty("item"), owner.Id, null, null);

        AssertActors(await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/verify", admin), owner.Id, admin.Id, null);
        await AssertEverywhereAsync(vehicleId, agreementId, owner, operatorUser, admin, owner.Id, admin.Id, null);

        // Terminated by the operator, not the creator.
        var terminated = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/terminate", operatorUser, new { reason = "No longer needed." });
        AssertActors(terminated, owner.Id, admin.Id, operatorUser.Id);
        await AssertEverywhereAsync(vehicleId, agreementId, owner, operatorUser, admin, owner.Id, admin.Id, operatorUser.Id);

        Assert.Equal([$"{owner.Id}|{operatorUser.Id}".ToUpperInvariant()], await ColumnsAsync(agreementId));
        await AssertHistoryAsync(vehicleId, agreementId, owner, ("AGREEMENT_CREATED", owner.Id), ("AGREEMENT_SUBMITTED", owner.Id), ("AGREEMENT_VERIFIED", admin.Id), ("AGREEMENT_TERMINATED", operatorUser.Id));
    }

    [SqlServerFact]
    public async Task A_rejected_agreement_reports_the_rejecting_reviewer_in_verified_by_user_id()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, Contract(operatorUser), 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);

        var rejected = await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/reject", admin, new { reason = "Missing contract." });

        Assert.Equal("REJECTED", rejected.GetProperty("status").GetString());
        AssertActors(rejected, owner.Id, admin.Id, null);
        await AssertEverywhereAsync(vehicleId, agreementId, owner, operatorUser, admin, owner.Id, admin.Id, null);
        await AssertHistoryAsync(vehicleId, agreementId, owner, ("AGREEMENT_CREATED", owner.Id), ("AGREEMENT_SUBMITTED", owner.Id), ("AGREEMENT_REJECTED", admin.Id));
    }

    /// <summary>The seller created the agreement; after a transfer the buyer decommissions the vehicle, terminating it.</summary>
    [SqlServerFact]
    public async Task A_termination_by_decommissioning_reports_the_user_who_changed_the_vehicle_status()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var seller = await db.SignUpAsync();
        var buyer = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(seller, admin);
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), seller, Contract(operatorUser), 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", seller);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/verify", admin);
        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", seller, new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", buyer, new { status = "DECOMMISSIONED" });

        var agreement = await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", buyer);
        Assert.Equal(("TERMINATED", "Vehicle decommissioned."), (agreement.GetProperty("status").GetString(), agreement.GetProperty("terminationReason").GetString()));
        AssertActors(agreement, seller.Id, admin.Id, buyer.Id);
        AssertActors((await db.SendOkAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{agreementId}", admin)).GetProperty("item"), seller.Id, admin.Id, buyer.Id);
        Assert.Equal([$"{seller.Id}|{buyer.Id}".ToUpperInvariant()], await ColumnsAsync(agreementId));
        await AssertHistoryAsync(vehicleId, agreementId, buyer, ("AGREEMENT_CREATED", seller.Id), ("AGREEMENT_SUBMITTED", seller.Id), ("AGREEMENT_VERIFIED", admin.Id), ("AGREEMENT_TERMINATED", buyer.Id));
    }

    [SqlServerFact]
    public async Task An_expired_agreement_has_no_termination_actor_before_or_after_its_expiry_is_stored()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, Contract(await db.SignUpAsync()), 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/verify", admin);
        await db.ExecuteSqlAsync("UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = DATEADD(day, 1, StartDate) WHERE Id = @id", ("@id", agreementId));

        var reported = await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", owner);
        Assert.Equal("EXPIRED", reported.GetProperty("status").GetString());
        AssertActors(reported, owner.Id, admin.Id, null);

        // A change of the vehicle stores the expiry: still no termination actor, in the response or the row.
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" });
        AssertActors(await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", owner), owner.Id, admin.Id, null);
        Assert.Equal(["EXPIRED|NULL"], await db.QueryAsync(
            "SELECT Status + '|' + ISNULL(CONVERT(varchar(36), TerminatedByUserId), 'NULL') FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", agreementId)));
    }

    [SqlServerFact]
    public async Task Who_may_read_an_agreement_is_unchanged()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, Contract(await db.SignUpAsync()), 201)).GetProperty("id").GetGuid();
        var stranger = await db.SignUpAsync();

        // Party route: no relation is 404, and PLATFORM_ADMIN grants nothing there.
        foreach (var user in new[] { stranger, admin })
        {
            var response = await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", user);
            Assert.Equal((404, "Vehicle.NotFound"), ((int)response.StatusCode, await ErrorCodeAsync(response)));
        }

        // Platform route: PLATFORM_ADMIN only.
        Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{agreementId}", owner)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{agreementId}", null)).StatusCode);
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", null)).StatusCode);
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static string Platform(Guid vehicleId) => $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements";

    /// <summary>A non-exclusive service contract starting on <see cref="Today"/>.</summary>
    private static object Contract(TestUser operatorUser) =>
        new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today };

    private static void AssertActors(JsonElement agreement, Guid createdBy, Guid? verifiedBy, Guid? terminatedBy) =>
        Assert.Equal(
            (createdBy, verifiedBy, terminatedBy),
            (agreement.GetProperty("createdByUserId").GetGuid(), OptionalGuid(agreement, "verifiedByUserId"), OptionalGuid(agreement, "terminatedByUserId")));

    private static Guid? OptionalGuid(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : element.GetProperty(name).GetGuid();

    /// <summary>The same actors on the party detail, the vehicle's list, the operator's "my agreements" and the review detail.</summary>
    private async Task AssertEverywhereAsync(Guid vehicleId, Guid agreementId, TestUser owner, TestUser operatorUser, TestUser admin, Guid createdBy, Guid? verifiedBy, Guid? terminatedBy)
    {
        AssertActors(await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", owner), createdBy, verifiedBy, terminatedBy);
        AssertActors(await ListedAsync($"{Agreements(vehicleId)}?pageSize=100", owner, agreementId), createdBy, verifiedBy, terminatedBy);
        AssertActors(await ListedAsync("/api/vehicle-operating-agreements?pageSize=100", operatorUser, agreementId), createdBy, verifiedBy, terminatedBy);
        AssertActors((await db.SendOkAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{agreementId}", admin)).GetProperty("item"), createdBy, verifiedBy, terminatedBy);
    }

    private async Task<JsonElement> ListedAsync(string path, TestUser user, Guid agreementId) =>
        (await db.SendOkAsync(HttpMethod.Get, path, user)).GetProperty("items").EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == agreementId);

    /// <summary>The history's actors are the ones the agreement reports (the creator and terminator come from the same row).</summary>
    private async Task AssertHistoryAsync(Guid vehicleId, Guid agreementId, TestUser reader, params (string Action, Guid Actor)[] expected) =>
        Assert.Equal(
            expected,
            (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}/history?pageSize=100", reader)).GetProperty("items").EnumerateArray()
                .Select(e => (e.GetProperty("action").GetString()!, e.GetProperty("actorUserId").GetGuid())));

    private Task<List<string>> ColumnsAsync(Guid agreementId) =>
        db.QueryAsync("SELECT CONVERT(varchar(36), CreatedByUserId) + '|' + CONVERT(varchar(36), TerminatedByUserId) FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", agreementId));
}
