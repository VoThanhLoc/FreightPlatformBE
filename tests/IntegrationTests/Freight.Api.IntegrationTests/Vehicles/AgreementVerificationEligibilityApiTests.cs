using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// Agreement verification eligibility over HTTP and real SQL Server: PLATFORM_ADMIN only, the review detail's 404s, the
/// domain's blockers in verify's order (the first is what verify then fails with), and a read that changes nothing.
/// </summary>
public sealed class AgreementVerificationEligibilityApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private const string OwnerChangedMessage = "The vehicle's verified owner is no longer the party that granted this agreement.";
    private const string AlreadyEndedMessage = "The agreement's end date has passed.";
    private const string ConflictMessage = "An active agreement already grants incompatible operating rights for an overlapping period.";

    /// <summary>A day after <see cref="Today"/>: written straight into the row to end an agreement in the past.</summary>
    private const string PastEndDate = "2026-01-02";

    [SqlServerFact]
    public async Task A_verifiable_agreement_has_no_blockers_as_of_the_evaluation_time_and_verify_then_succeeds()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var agreement = await PendingAsync(vehicleId, owner);

        var before = DateTimeOffset.UtcNow;
        var eligibility = await db.SendOkAsync(HttpMethod.Get, Eligibility(vehicleId, agreement), admin);
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(["blockers", "canVerify", "evaluatedAt"], eligibility.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.True(eligibility.GetProperty("canVerify").GetBoolean());
        Assert.Empty(eligibility.GetProperty("blockers").EnumerateArray());
        var evaluatedAt = eligibility.GetProperty("evaluatedAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.Zero, evaluatedAt.Offset);
        Assert.InRange(evaluatedAt, before.AddSeconds(-1), after.AddSeconds(1));

        var verified = await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreement}/verify", admin);
        Assert.Equal("ACTIVE", verified.GetProperty("status").GetString());
    }

    [SqlServerFact]
    public async Task An_agreement_whose_granting_owner_is_no_longer_the_verified_owner_is_blocked()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var agreement = await PendingAsync(vehicleId, owner);
        await TransferOwnershipAsync(vehicleId, owner, admin);

        await AssertBlockersAsync(vehicleId, agreement, admin, ("Agreement.OwnerChanged", OwnerChangedMessage));
    }

    [SqlServerFact]
    public async Task An_agreement_past_its_end_date_is_blocked()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var agreement = await PendingAsync(vehicleId, owner);
        await EndInThePastAsync(agreement);

        await AssertBlockersAsync(vehicleId, agreement, admin, ("Agreement.AlreadyEnded", AlreadyEndedMessage));
    }

    [SqlServerFact]
    public async Task An_overlapping_active_exclusive_agreement_is_a_conflict_without_revealing_it()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var active = await PendingAsync(vehicleId, owner);
        var pending = await PendingAsync(vehicleId, owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{active}/verify", admin);

        var blocker = (await db.SendOkAsync(HttpMethod.Get, Eligibility(vehicleId, pending), admin)).GetProperty("blockers").EnumerateArray().Single();
        Assert.Equal(["code", "message"], blocker.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(active.ToString(), blocker.GetRawText(), StringComparison.OrdinalIgnoreCase);
        await AssertBlockersAsync(vehicleId, pending, admin, ("Agreement.Conflict", ConflictMessage));
    }

    [SqlServerFact]
    public async Task Several_blockers_are_reported_in_verify_order()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var active = await PendingAsync(vehicleId, owner);
        var pending = await PendingAsync(vehicleId, owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{active}/verify", admin);
        await TransferOwnershipAsync(vehicleId, owner, admin);
        await EndInThePastAsync(pending);

        await AssertBlockersAsync(
            vehicleId,
            pending,
            admin,
            ("Agreement.OwnerChanged", OwnerChangedMessage),
            ("Agreement.AlreadyEnded", AlreadyEndedMessage),
            ("Agreement.Conflict", ConflictMessage));
    }

    [SqlServerFact]
    public async Task An_agreement_of_a_decommissioned_vehicle_is_blocked_only_by_the_decommissioning()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var agreement = await PendingAsync(vehicleId, owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" });
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });

        await AssertBlockersAsync(vehicleId, agreement, admin, ("Vehicle.Decommissioned", "The vehicle is decommissioned and cannot be changed."));
    }

    [SqlServerFact]
    public async Task Unknown_or_mismatched_ids_are_not_found_like_the_review_detail()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var agreement = await PendingAsync(vehicleId, owner);
        var otherVehicle = await db.RegisterVerifiedVehicleAsync(owner, admin);

        foreach (var (vehicle, id, code) in new[]
        {
            (Guid.CreateVersion7(), agreement, "Vehicle.NotFound"),
            (vehicleId, Guid.CreateVersion7(), "Agreement.NotFound"),
            (otherVehicle, agreement, "Agreement.NotFound"),
        })
        {
            var response = await db.SendAsync(HttpMethod.Get, Eligibility(vehicle, id), admin);
            Assert.Equal((404, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
            var detail = await db.SendAsync(HttpMethod.Get, $"{Platform(vehicle)}/{id}", admin);
            Assert.Equal((404, code), ((int)detail.StatusCode, await ErrorCodeAsync(detail)));
        }
    }

    [SqlServerFact]
    public async Task Only_platform_admins_may_ask_and_anonymous_callers_are_unauthorized()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var operatorUser = await db.SignUpAsync();
        var agreement = await PendingAsync(vehicleId, owner, operatorUser);

        foreach (var user in new[] { owner, operatorUser, await db.SignUpAsync() })
        {
            Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, Eligibility(vehicleId, agreement), user)).StatusCode);
            Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, Eligibility(Guid.CreateVersion7(), Guid.CreateVersion7()), user)).StatusCode);
        }

        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, Eligibility(vehicleId, agreement), null)).StatusCode);
        Assert.Equal(200, (int)(await db.SendAsync(HttpMethod.Get, Eligibility(vehicleId, agreement), admin)).StatusCode);
    }

    /// <summary>
    /// A lapsed agreement is stored as active until the next change of the vehicle stores its expiry. The read sees it as
    /// expired (so it does not conflict) and changes nothing: no row version moves, no audit entry, no stored expiry. Verify,
    /// a change, still stores the expiry as before.
    /// </summary>
    [SqlServerFact]
    public async Task Asking_changes_nothing_and_does_not_store_the_expiry_of_a_lapsed_agreement()
    {
        var (admin, owner, vehicleId) = await VehicleAsync();
        var lapsed = await PendingAsync(vehicleId, owner);
        var pending = await PendingAsync(vehicleId, owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{lapsed}/verify", admin);
        await EndInThePastAsync(lapsed);
        var vehicleVersion = await RowVersionAsync("Vehicles", vehicleId);
        var agreementVersions = await AgreementRowVersionsAsync(vehicleId);
        var auditEntries = await AuditCountAsync(vehicleId);

        for (var i = 0; i < 3; i++)
        {
            Assert.True((await db.SendOkAsync(HttpMethod.Get, Eligibility(vehicleId, pending), admin)).GetProperty("canVerify").GetBoolean());
            Assert.False((await db.SendOkAsync(HttpMethod.Get, Eligibility(vehicleId, lapsed), admin)).GetProperty("canVerify").GetBoolean());
        }

        Assert.Equal(vehicleVersion, await RowVersionAsync("Vehicles", vehicleId));
        Assert.Equal(agreementVersions, await AgreementRowVersionsAsync(vehicleId));
        Assert.Equal(auditEntries, await AuditCountAsync(vehicleId));
        Assert.Equal(["ACTIVE"], await db.QueryAsync("SELECT Status FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", lapsed)));

        Assert.Equal("ACTIVE", (await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{pending}/verify", admin)).GetProperty("status").GetString());
        Assert.Equal(["EXPIRED"], await db.QueryAsync("SELECT Status FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", lapsed)));
        Assert.NotEqual(vehicleVersion, await RowVersionAsync("Vehicles", vehicleId));
    }

    private static string Platform(Guid vehicleId) => $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements";

    private static string Eligibility(Guid vehicleId, Guid agreementId) => $"{Platform(vehicleId)}/{agreementId}/verification-eligibility";

    /// <summary>
    /// The blockers are exactly <paramref name="expected"/>, in order, with nothing changed; verify then fails with the first
    /// one (422, same code), exactly as before this endpoint existed.
    /// </summary>
    private async Task AssertBlockersAsync(Guid vehicleId, Guid agreementId, TestUser admin, params (string Code, string Message)[] expected)
    {
        var vehicleVersion = await RowVersionAsync("Vehicles", vehicleId);
        var auditEntries = await AuditCountAsync(vehicleId);

        var eligibility = await db.SendOkAsync(HttpMethod.Get, Eligibility(vehicleId, agreementId), admin);

        Assert.False(eligibility.GetProperty("canVerify").GetBoolean());
        Assert.Equal(
            expected,
            eligibility.GetProperty("blockers").EnumerateArray().Select(b => (b.GetProperty("code").GetString()!, b.GetProperty("message").GetString()!)));
        Assert.Equal(vehicleVersion, await RowVersionAsync("Vehicles", vehicleId));
        Assert.Equal(auditEntries, await AuditCountAsync(vehicleId));

        var verify = await db.SendAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/verify", admin);
        Assert.Equal((422, expected[0].Code), ((int)verify.StatusCode, await ErrorCodeAsync(verify)));
    }

    private async Task<(TestUser Admin, TestUser Owner, Guid VehicleId)> VehicleAsync()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        return (admin, owner, await db.RegisterVerifiedVehicleAsync(owner, admin));
    }

    /// <summary>A submitted, open-ended lease (exclusive) starting on <see cref="Today"/>, to a new user unless one is given.</summary>
    private async Task<Guid> PendingAsync(Guid vehicleId, TestUser owner, TestUser? operatorUser = null)
    {
        var operatorId = (operatorUser ?? await db.SignUpAsync()).Id;
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner,
            new { agreementType = "LEASE", operatorType = "USER", operatorUserId = operatorId, startDate = Today }, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements/{agreementId}/submit", owner);
        return agreementId;
    }

    private async Task TransferOwnershipAsync(Guid vehicleId, TestUser owner, TestUser admin)
    {
        var buyer = await db.SignUpAsync();
        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", owner, new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);
    }

    /// <summary>An agreement cannot be submitted after its end date; the end date is moved into the past afterwards.</summary>
    private Task EndInThePastAsync(Guid agreementId) =>
        db.ExecuteSqlAsync($"UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = '{PastEndDate}' WHERE Id = @id", ("@id", agreementId));

    private async Task<string> RowVersionAsync(string table, Guid id) =>
        (await db.QueryAsync($"SELECT CONVERT(varchar(34), RowVersion, 1) FROM [vehicles].[{table}] WHERE Id = @id", ("@id", id))).Single();

    private Task<List<string>> AgreementRowVersionsAsync(Guid vehicleId) =>
        db.QueryAsync("SELECT CONVERT(varchar(36), Id) + ':' + CONVERT(varchar(34), RowVersion, 1) + ':' + Status FROM [vehicles].[VehicleOperatingAgreements] WHERE VehicleId = @id ORDER BY Id", ("@id", vehicleId));

    private async Task<string> AuditCountAsync(Guid vehicleId) =>
        (await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id", ("@id", vehicleId))).Single();
}
