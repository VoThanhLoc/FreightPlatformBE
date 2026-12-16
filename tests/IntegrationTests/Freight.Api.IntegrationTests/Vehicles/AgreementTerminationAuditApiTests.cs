using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// The audit trail of agreement terminations over HTTP and real SQL Server: a manual termination stores its reason in the
/// audit entry, and decommissioning stores one termination entry per agreement it terminated, next to the status change,
/// in the same transaction, so a failed commit leaves neither the changes nor any of their entries.
/// </summary>
public sealed class AgreementTerminationAuditApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private const string NoDetails = "<none>";

    [SqlServerFact]
    public async Task Manual_termination_audits_the_reason_as_stored_or_none_without_one()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var withReason = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var withoutReason = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var blankReason = await CreateAsync(vehicleId, owner, operatorUser);

        var terminated = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{withReason}/terminate", owner, new { reason = "  Owner ended   the contract.  " });
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{withoutReason}/terminate", owner, new { });
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{blankReason}/terminate", owner, new { reason = "   " });

        Assert.Equal("Owner ended the contract.", terminated.GetProperty("terminationReason").GetString());
        Assert.Equal([Audit(owner, "Owner ended the contract.")], await TerminationAuditAsync(withReason));
        Assert.Equal([Audit(owner, NoDetails)], await TerminationAuditAsync(withoutReason));
        Assert.Equal([Audit(owner, NoDetails)], await TerminationAuditAsync(blankReason));
    }

    [SqlServerFact]
    public async Task Decommissioning_audits_one_termination_per_agreement_it_terminated_and_none_for_expired_ones()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var lapsed = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var endsToday = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var openEnded = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var draft = await CreateAsync(vehicleId, owner, operatorUser);
        var pending = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{pending}/submit", owner);
        var terminatedEarlier = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{terminatedEarlier}/terminate", owner, new { reason = "Not needed." });
        var rejected = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{rejected}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{rejected}/reject", admin, new { reason = "Missing contract." });
        await LapseAsync(lapsed);
        await EndTodayAsync(endsToday);

        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });

        // One entry per agreement terminated: the decommissioning actor, the stored reason and the termination time.
        foreach (var id in new[] { endsToday, openEnded, draft, pending })
        {
            Assert.Equal("TERMINATED", await ColumnAsync(id, "Status"));
            Assert.Equal([Audit(owner, "Vehicle decommissioned.")], await TerminationAuditAsync(id));
        }

        // The expired and the rejected agreements get none; the one terminated before keeps its single entry.
        Assert.Equal("EXPIRED", await ColumnAsync(lapsed, "Status"));
        Assert.Empty(await TerminationAuditAsync(lapsed));
        Assert.Empty(await TerminationAuditAsync(rejected));
        Assert.Equal([Audit(owner, "Not needed.")], await TerminationAuditAsync(terminatedEarlier));

        // The status change is audited once, at the same instant, and no entry is duplicated.
        Assert.Equal(
            [$"{Upper(owner)}|DECOMMISSIONED"],
            await db.QueryAsync("""
                SELECT CONCAT(s.ActorUserId, '|', s.Details) FROM [vehicles].[VehicleAuditEntries] s
                WHERE s.VehicleId = @id AND s.Action = 'VEHICLE_STATUS_CHANGED'
                  AND s.OccurredAt = (SELECT MAX(TerminatedAt) FROM [vehicles].[VehicleOperatingAgreements] WHERE VehicleId = @id)
                """, ("@id", vehicleId)));
        Assert.Equal(["0"], await db.QueryAsync("""
            SELECT COUNT(*) FROM (SELECT Action, TargetResourceId FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id
            GROUP BY Action, TargetResourceId HAVING COUNT(*) > 1) d
            """, ("@id", vehicleId)));
    }

    [SqlServerFact]
    public async Task A_decommission_whose_commit_fails_stores_neither_the_changes_nor_any_audit_entry()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var active = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var draft = await CreateAsync(vehicleId, owner, operatorUser);
        var trigger = $"TR_Test_FailAgreementTerminationAudit_{vehicleId:N}";

        // The failure is raised by SQL Server inside the commit, by the last kind of row it writes for this vehicle only.
        await db.ExecuteSqlAsync($"""
            CREATE TRIGGER [vehicles].[{trigger}] ON [vehicles].[VehicleAuditEntries] AFTER INSERT AS
            BEGIN
                IF EXISTS (SELECT 1 FROM inserted WHERE VehicleId = '{vehicleId}' AND Action = 'AGREEMENT_TERMINATED')
                    THROW 50000, 'Simulated audit write failure.', 1;
            END
            """);
        try
        {
            // Other audit entries of the vehicle are still written: the trigger refuses only termination entries.
            await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" });
            var vehicleVersion = await RowVersionAsync("Vehicles", vehicleId);
            var auditCount = await AuditCountAsync(vehicleId);

            var failed = await db.SendAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });

            Assert.Equal(500, (int)failed.StatusCode);
            Assert.Equal(["INACTIVE"], await db.QueryAsync("SELECT Status FROM [vehicles].[Vehicles] WHERE Id = @id", ("@id", vehicleId)));
            Assert.Equal(vehicleVersion, await RowVersionAsync("Vehicles", vehicleId));
            Assert.Equal(("ACTIVE", string.Empty), (await ColumnAsync(active, "Status"), await ColumnAsync(active, "TerminatedAt")));
            Assert.Equal(("DRAFT", string.Empty), (await ColumnAsync(draft, "Status"), await ColumnAsync(draft, "TerminatedAt")));
            Assert.Equal(auditCount, await AuditCountAsync(vehicleId));
        }
        finally
        {
            await db.ExecuteSqlAsync($"DROP TRIGGER [vehicles].[{trigger}]");
        }

        // Retried once the store accepts it: everything is written exactly once.
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });
        Assert.Equal(["DECOMMISSIONED"], await db.QueryAsync("SELECT Status FROM [vehicles].[Vehicles] WHERE Id = @id", ("@id", vehicleId)));
        Assert.Equal([Audit(owner, "Vehicle decommissioned.")], await TerminationAuditAsync(active));
        Assert.Equal([Audit(owner, "Vehicle decommissioned.")], await TerminationAuditAsync(draft));
        Assert.Equal(["1"], await db.QueryAsync(
            "SELECT COUNT(*) FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id AND Action = 'VEHICLE_STATUS_CHANGED' AND Details = 'DECOMMISSIONED'", ("@id", vehicleId)));
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static string Upper(TestUser user) => user.Id.ToString().ToUpperInvariant();

    /// <summary>An expected termination entry: actor, details, and that it matches what the agreement stores.</summary>
    private static string Audit(TestUser actor, string details) => $"{Upper(actor)}|{details}|matches agreement";

    /// <summary>
    /// The agreement's termination entries, each with its actor and details, checked against the agreement row: same
    /// actor, same reason (both absent or equal) and the termination time as the time of the entry.
    /// </summary>
    private Task<List<string>> TerminationAuditAsync(Guid agreementId) =>
        db.QueryAsync($"""
            SELECT CONCAT(e.ActorUserId, '|', ISNULL(e.Details, '{NoDetails}'), '|',
                CASE WHEN e.VehicleId = g.VehicleId AND e.ActorUserId = g.TerminatedByUserId AND e.OccurredAt = g.TerminatedAt
                      AND ISNULL(e.Details, '{NoDetails}') = ISNULL(g.TerminationReason, '{NoDetails}')
                     THEN 'matches agreement' ELSE 'differs from agreement' END)
            FROM [vehicles].[VehicleAuditEntries] e JOIN [vehicles].[VehicleOperatingAgreements] g ON g.Id = e.TargetResourceId
            WHERE e.TargetResourceId = @id AND e.Action = 'AGREEMENT_TERMINATED'
            """, ("@id", agreementId));

    private async Task<string> AuditCountAsync(Guid vehicleId) =>
        (await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id", ("@id", vehicleId))).Single();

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

    private async Task<string> ColumnAsync(Guid agreementId, string column) =>
        (await db.QueryAsync($"SELECT [{column}] FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", agreementId))).Single();

    private async Task<string> RowVersionAsync(string table, Guid id) =>
        (await db.QueryAsync($"SELECT CONVERT(varchar(34), RowVersion, 1) FROM [vehicles].[{table}] WHERE Id = @id", ("@id", id))).Single();
}
