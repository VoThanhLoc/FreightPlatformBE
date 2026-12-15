using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// Agreement expiry over HTTP and real SQL Server: reported as of today on every read, and stored as <c>EXPIRED</c> by the
/// next successful change of the vehicle, whichever change it is, in the same transaction. A refused change stores
/// nothing. Lapsed agreements are made by moving their end date into the past directly (the API takes no past end date).
/// </summary>
public sealed class AgreementExpiryPersistenceApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    [SqlServerFact]
    public async Task Decommissioning_stores_lapsed_agreements_as_expired_and_terminates_only_those_still_open()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var lapsed = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var endsToday = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var openEnded = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var draft = await CreateAsync(vehicleId, owner, operatorUser);
        var pending = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{pending}/submit", owner);
        await LapseAsync(lapsed);
        await EndTodayAsync(endsToday);
        Assert.Equal("ACTIVE", await StoredAsync(lapsed));
        Assert.Equal("EXPIRED", await ReportedAsync(vehicleId, lapsed, owner));

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });

        Assert.Equal("EXPIRED", await StoredAsync(lapsed));
        Assert.Equal(string.Empty, await ColumnAsync(lapsed, "TerminatedAt"));
        Assert.Equal(string.Empty, await ColumnAsync(lapsed, "TerminationReason"));
        Assert.Equal("EXPIRED", await ReportedAsync(vehicleId, lapsed, owner));
        foreach (var id in new[] { endsToday, openEnded, draft, pending })
        {
            Assert.Equal("TERMINATED", await StoredAsync(id));
            Assert.Equal("Vehicle decommissioned.", await ColumnAsync(id, "TerminationReason"));
            Assert.Equal("TERMINATED", await ReportedAsync(vehicleId, id, owner));
        }

        // Nothing is left stored as ACTIVE, and every agreement is kept.
        Assert.Equal(
            ["EXPIRED", "TERMINATED", "TERMINATED", "TERMINATED", "TERMINATED"],
            await db.QueryAsync("SELECT Status FROM [vehicles].[VehicleOperatingAgreements] WHERE VehicleId = @id ORDER BY Status", ("@id", vehicleId)));
    }

    [SqlServerFact]
    public async Task Creating_an_agreement_stores_lapsed_ones_as_expired_and_keeps_agreements_ending_today_or_open_ended_active()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var lapsed = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var endsToday = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var openEnded = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        await LapseAsync(lapsed);
        await EndTodayAsync(endsToday);

        await CreateAsync(vehicleId, owner, operatorUser);

        Assert.Equal("EXPIRED", await StoredAsync(lapsed));
        foreach (var id in new[] { endsToday, openEnded })
        {
            Assert.Equal("ACTIVE", await StoredAsync(id));
            Assert.Equal("ACTIVE", await ReportedAsync(vehicleId, id, owner));
        }

        // The SQL status filters agree with the stored and the computed status.
        var mine = await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?role=OWNER&status=EXPIRED&pageSize=100", owner);
        Assert.Equal([lapsed], mine.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
        var active = await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}?status=ACTIVE&pageSize=100", owner);
        Assert.Equal(2, active.GetProperty("items").GetArrayLength());
    }

    [SqlServerFact]
    public async Task Requesting_and_verifying_an_ownership_transfer_store_lapsed_agreements_as_expired()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var first = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var second = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var buyer = await db.SignUpAsync();
        await LapseAsync(first);

        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", owner,
            new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        Assert.Equal("EXPIRED", await StoredAsync(first));
        Assert.Equal("ACTIVE", await StoredAsync(second));

        await LapseAsync(second);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);
        Assert.Equal("EXPIRED", await StoredAsync(second));
    }

    [SqlServerFact]
    public async Task Rejecting_a_pending_agreement_rejects_only_it_and_stores_lapsed_agreements_as_expired()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var lapsed = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var openEnded = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var pending = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{pending}/submit", owner);
        await LapseAsync(lapsed);

        var rejected = await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{pending}/reject", admin, new { reason = "Missing contract." });

        Assert.Equal("REJECTED", rejected.GetProperty("status").GetString());
        Assert.Equal("REJECTED", await StoredAsync(pending));
        Assert.Equal("EXPIRED", await StoredAsync(lapsed));
        Assert.Equal("ACTIVE", await StoredAsync(openEnded));
    }

    [SqlServerFact]
    public async Task A_refused_change_stores_nothing_and_repeated_changes_store_expiry_once()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var lapsed = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        await LapseAsync(lapsed);
        var agreementVersion = await RowVersionAsync("VehicleOperatingAgreements", lapsed);
        var vehicleVersion = await RowVersionAsync("Vehicles", vehicleId);

        // Refused by the domain after the aggregate was loaded: 422, and neither row is written.
        var refused = await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "ACTIVE" });
        Assert.Equal(422, (int)refused.StatusCode);
        Assert.Equal("Vehicle.StatusUnchanged", await ErrorCodeAsync(refused));
        Assert.Equal("ACTIVE", await StoredAsync(lapsed));
        Assert.Equal(agreementVersion, await RowVersionAsync("VehicleOperatingAgreements", lapsed));
        Assert.Equal(vehicleVersion, await RowVersionAsync("Vehicles", vehicleId));
        Assert.Equal("EXPIRED", await ReportedAsync(vehicleId, lapsed, owner));

        // The next successful change stores it; later changes leave the expired row alone and add no audit entry for it.
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" });
        Assert.Equal("EXPIRED", await StoredAsync(lapsed));
        var expiredVersion = await RowVersionAsync("VehicleOperatingAgreements", lapsed);
        Assert.NotEqual(agreementVersion, expiredVersion);

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "ACTIVE" });
        await CreateAsync(vehicleId, owner, operatorUser);
        Assert.Equal("EXPIRED", await StoredAsync(lapsed));
        Assert.Equal(expiredVersion, await RowVersionAsync("VehicleOperatingAgreements", lapsed));
        Assert.Equal(
            ["AGREEMENT_CREATED", "AGREEMENT_SUBMITTED", "AGREEMENT_VERIFIED"],
            await db.QueryAsync("SELECT Action FROM [vehicles].[VehicleAuditEntries] WHERE TargetResourceId = @id ORDER BY OccurredAt", ("@id", lapsed)));
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private async Task<(TestUser Admin, TestUser Owner, TestUser Operator, Guid VehicleId)> VehicleAsync()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        return (admin, owner, operatorUser, await db.RegisterVerifiedVehicleAsync(owner, admin));
    }

    /// <summary>An open-ended service contract (non-exclusive, so any number coexist), as a draft.</summary>
    private async Task<Guid> CreateAsync(Guid vehicleId, TestUser owner, TestUser operatorUser) =>
        (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }, 201))
        .GetProperty("id").GetGuid();

    private async Task<Guid> ActiveAsync(Guid vehicleId, TestUser owner, TestUser admin, TestUser operatorUser)
    {
        var agreementId = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        return agreementId;
    }

    /// <summary>Ends the agreement the day after it started (<see cref="VehiclesDatabaseFixture.Today"/>), long before today.</summary>
    private Task<int> LapseAsync(Guid agreementId) =>
        db.ExecuteSqlAsync("UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = DATEADD(day, 1, StartDate) WHERE Id = @id", ("@id", agreementId));

    /// <summary>Ends the agreement today (UTC), its last day in effect.</summary>
    private Task<int> EndTodayAsync(Guid agreementId) =>
        db.ExecuteSqlAsync("UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = @today WHERE Id = @id", ("@today", DateTime.UtcNow.Date), ("@id", agreementId));

    private async Task<string> StoredAsync(Guid agreementId) => await ColumnAsync(agreementId, "Status");

    private async Task<string> ColumnAsync(Guid agreementId, string column) =>
        (await db.QueryAsync($"SELECT [{column}] FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", agreementId))).Single();

    private async Task<string> RowVersionAsync(string table, Guid id) =>
        (await db.QueryAsync($"SELECT CONVERT(varchar(34), RowVersion, 1) FROM [vehicles].[{table}] WHERE Id = @id", ("@id", id))).Single();

    private async Task<string?> ReportedAsync(Guid vehicleId, Guid agreementId, TestUser user) =>
        (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", user)).GetProperty("status").GetString();
}
