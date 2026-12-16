using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using Xunit.Abstractions;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// Agreement history over HTTP and real SQL Server: the party route (exactly the agreement detail's access) and the
/// platform route (PLATFORM_ADMIN, the review detail's 404s), isolation between agreements, paging, and the query plan.
/// </summary>
public sealed class AgreementHistoryApiTests(VehiclesDatabaseFixture db, ITestOutputHelper output) : IClassFixture<VehiclesDatabaseFixture>
{
    [SqlServerFact]
    public async Task The_full_lifecycle_is_returned_per_agreement_oldest_first_and_never_mixed_with_other_records()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var terminated = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{terminated}/terminate", owner, new { reason = "Ended early." });
        var rejected = await CreateAsync(vehicleId, owner, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{rejected}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{rejected}/reject", admin, new { reason = "Missing contract." });
        var decommissioned = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        var draft = await CreateAsync(vehicleId, owner, operatorUser);
        var otherVehicle = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var foreign = await ActiveAsync(otherVehicle, owner, admin, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "INACTIVE" });
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });

        var history = await HistoryAsync($"{Agreements(vehicleId)}/{terminated}/history", owner);
        Assert.Equal(
            [("AGREEMENT_CREATED", owner.Id, (string?)null), ("AGREEMENT_SUBMITTED", owner.Id, null), ("AGREEMENT_VERIFIED", admin.Id, null), ("AGREEMENT_TERMINATED", owner.Id, "Ended early.")],
            history.Select(e => (e.GetProperty("action").GetString()!, e.GetProperty("actorUserId").GetGuid(), e.GetProperty("reason").GetString())));
        Assert.All(history, e => Assert.Equal(["action", "actorUserId", "id", "occurredAt", "reason"], e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        var times = history.Select(e => e.GetProperty("occurredAt").GetDateTimeOffset()).ToList();
        Assert.Equal(times.Order(), times);

        // The rejection reason is an agreement fact, not invented from the audit entry.
        Assert.Equal(
            [("AGREEMENT_CREATED", (string?)null), ("AGREEMENT_SUBMITTED", null), ("AGREEMENT_REJECTED", null)],
            (await HistoryAsync($"{Agreements(vehicleId)}/{rejected}/history", owner)).Select(e => (e.GetProperty("action").GetString()!, e.GetProperty("reason").GetString())));

        // Terminations by decommissioning are part of the history, at the agreement's termination time.
        var last = (await HistoryAsync($"{Agreements(vehicleId)}/{decommissioned}/history", owner)).Last();
        Assert.Equal(("AGREEMENT_TERMINATED", "Vehicle decommissioned.", owner.Id), (last.GetProperty("action").GetString(), last.GetProperty("reason").GetString(), last.GetProperty("actorUserId").GetGuid()));
        Assert.Equal(await ColumnAsync(decommissioned, "CONVERT(varchar(40), TerminatedAt, 127)"), (await db.QueryAsync(
            "SELECT CONVERT(varchar(40), OccurredAt, 127) FROM [vehicles].[VehicleAuditEntries] WHERE Id = @id", ("@id", last.GetProperty("id").GetGuid()))).Single());
        Assert.Equal(
            ["AGREEMENT_CREATED", "AGREEMENT_TERMINATED"],
            (await HistoryAsync($"{Agreements(vehicleId)}/{draft}/history", owner)).Select(e => e.GetProperty("action").GetString()));

        // Each history is exactly that agreement's lifecycle entries; vehicle status entries and other agreements never appear.
        foreach (var (vehicle, agreement) in new[] { (vehicleId, terminated), (vehicleId, rejected), (vehicleId, decommissioned), (vehicleId, draft), (otherVehicle, foreign) })
        {
            var ids = (await HistoryAsync($"{Agreements(vehicle)}/{agreement}/history", owner)).Select(e => e.GetProperty("id").GetGuid().ToString().ToUpperInvariant()).Order().ToList();
            Assert.Equal(
                await db.QueryAsync("SELECT CONVERT(varchar(36), Id) FROM [vehicles].[VehicleAuditEntries] WHERE TargetResourceId = @id AND Action LIKE 'AGREEMENT[_]%' ORDER BY CONVERT(varchar(36), Id)", ("@id", agreement)),
                ids);
        }

        Assert.Equal(["2"], await db.QueryAsync("SELECT COUNT(*) FROM [vehicles].[VehicleAuditEntries] WHERE VehicleId = @id AND Action = 'VEHICLE_STATUS_CHANGED'", ("@id", vehicleId)));

        // The platform route returns the same history.
        Assert.Equal(
            (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{terminated}/history", owner)).GetRawText(),
            (await db.SendOkAsync(HttpMethod.Get, $"{Platform(vehicleId)}/{terminated}/history", admin)).GetRawText());
    }

    [SqlServerFact]
    public async Task Pages_of_one_entry_walk_the_history_in_a_stable_order_and_paging_is_validated()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var agreement = await ActiveAsync(vehicleId, owner, admin, operatorUser);
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreement}/terminate", owner, new { });
        var path = $"{Agreements(vehicleId)}/{agreement}/history";
        var all = (await HistoryAsync(path, owner)).Select(e => e.GetRawText()).ToList();
        Assert.Equal(4, all.Count);

        foreach (var (route, user) in new[] { (path, owner), ($"{Platform(vehicleId)}/{agreement}/history", admin) })
        {
            var walked = new List<string>();
            for (var page = 1; page <= 5; page++)
            {
                var result = await db.SendOkAsync(HttpMethod.Get, $"{route}?page={page}&pageSize=1", user);
                Assert.Equal((page, 1, 4, 4), (result.GetProperty("page").GetInt32(), result.GetProperty("pageSize").GetInt32(), result.GetProperty("totalCount").GetInt32(), result.GetProperty("totalPages").GetInt32()));
                walked.AddRange(result.GetProperty("items").EnumerateArray().Select(e => e.GetRawText()));
            }

            Assert.Equal(all, walked);
            Assert.Equal(20, (await db.SendOkAsync(HttpMethod.Get, route, user)).GetProperty("pageSize").GetInt32());
            foreach (var query in new[] { "page=0", "pageSize=0", "pageSize=101" })
            {
                var refused = await db.SendAsync(HttpMethod.Get, $"{route}?{query}", user);
                Assert.Equal(400, (int)refused.StatusCode);
                Assert.Equal("Paging.Invalid", await ErrorCodeAsync(refused));
            }
        }

        // A manual termination without a reason has no reason in its entry.
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(all[^1]).RootElement.GetProperty("reason").ValueKind);
    }

    [SqlServerFact]
    public async Task The_party_route_answers_like_the_agreement_detail_and_the_platform_route_is_for_admins_only()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var ownerOrganization = await db.Inner.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);
        var agreement = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate = Today }, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreement}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreement}/verify", admin);
        var otherVehicle = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var foreign = await CreateAsync(otherVehicle, owner, await db.SignUpAsync());

        var dispatcher = (await db.Inner.AddMemberAsync(ownerOrganization, owner, "DISPATCHER")).User;
        var driver = (await db.Inner.AddMemberAsync(ownerOrganization, owner, "DRIVER")).User;
        var member = (await db.Inner.AddMemberAsync(ownerOrganization, owner, "MEMBER")).User;
        var carrierAccountant = (await db.Inner.AddMemberAsync(carrier, carrierOwner, "ACCOUNTANT")).User;
        var carrierDriver = (await db.Inner.AddMemberAsync(carrier, carrierOwner, "DRIVER")).User;
        var suspendedMember = await db.Inner.AddMemberAsync(ownerOrganization, owner, "ADMIN");
        await db.ExecuteSqlAsync("UPDATE [organizations].[OrganizationMembers] SET Status = 'SUSPENDED' WHERE Id = @id", ("@id", suspendedMember.MemberId));
        var unrelated = await db.SignUpAsync();
        var history = $"{Agreements(vehicleId)}/{agreement}/history";

        foreach (var (user, status, code) in new (TestUser, int, string?)[]
        {
            (owner, 200, null), (dispatcher, 200, null), (carrierOwner, 200, null), (carrierAccountant, 200, null),
            (driver, 403, "Vehicle.Forbidden"), (member, 403, "Vehicle.Forbidden"), (carrierDriver, 403, "Vehicle.Forbidden"),
            (suspendedMember.User, 404, "Vehicle.NotFound"), (unrelated, 404, "Vehicle.NotFound"), (admin, 404, "Vehicle.NotFound"),
        })
        {
            await AssertSameAsDetailAsync($"{Agreements(vehicleId)}/{agreement}", user, status, code);
        }

        // A suspended operator organization still reads; mismatched or unknown ids get the detail's 404s.
        await db.ExecuteSqlAsync("UPDATE [organizations].[Organizations] SET Status = 'SUSPENDED' WHERE Id = @id", ("@id", carrier));
        await AssertSameAsDetailAsync($"{Agreements(vehicleId)}/{agreement}", carrierAccountant, 200, null);
        await AssertSameAsDetailAsync($"{Agreements(vehicleId)}/{foreign}", owner, 404, "Agreement.NotFound");
        await AssertSameAsDetailAsync($"{Agreements(vehicleId)}/{Guid.CreateVersion7()}", owner, 404, "Agreement.NotFound");
        await AssertSameAsDetailAsync($"{Agreements(Guid.CreateVersion7())}/{agreement}", owner, 404, "Vehicle.NotFound");
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, history, null)).StatusCode);

        // Platform route: PLATFORM_ADMIN only (403 for parties and anyone else, even with unknown ids); the review detail's 404s.
        var platformHistory = $"{Platform(vehicleId)}/{agreement}/history";
        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, platformHistory, null)).StatusCode);
        foreach (var user in new[] { owner, dispatcher, carrierOwner, unrelated })
        {
            Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, platformHistory, user)).StatusCode);
            Assert.Equal(403, (int)(await db.SendAsync(HttpMethod.Get, $"{Platform(Guid.CreateVersion7())}/{Guid.CreateVersion7()}/history", user)).StatusCode);
        }

        Assert.Equal(3, (await db.SendOkAsync(HttpMethod.Get, platformHistory, admin)).GetProperty("totalCount").GetInt32());
        foreach (var (path, code) in new[]
        {
            ($"{Platform(Guid.CreateVersion7())}/{agreement}", "Vehicle.NotFound"),
            ($"{Platform(vehicleId)}/{Guid.CreateVersion7()}", "Agreement.NotFound"),
            ($"{Platform(vehicleId)}/{foreign}", "Agreement.NotFound"),
        })
        {
            await AssertSameAsDetailAsync(path, admin, 404, code);
        }

        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"{Platform(vehicleId)}/not-a-guid/history", admin)).StatusCode);
    }

    /// <summary>Needs plan-cache access (see <see cref="SqlServerPlanCacheFactAttribute"/>); skipped with that reason without it.</summary>
    [SqlServerPlanCacheFact]
    public async Task The_history_query_seeks_the_vehicle_index_and_needs_no_sort()
    {
        var (admin, owner, operatorUser, vehicleId) = await VehicleAsync();
        var agreement = await ActiveAsync(vehicleId, owner, admin, operatorUser);

        // Not a production volume: a spread of many vehicles with few entries each (as entries are written per action),
        // plus entries of other records on this vehicle, so the plan reflects the shape of the data rather than a tiny table.
        await db.ExecuteSqlAsync("""
            WITH n AS (SELECT TOP (20000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b)
            INSERT INTO [vehicles].[VehicleAuditEntries] (Id, VehicleId, ActorUserId, Action, TargetResourceId, Details, OccurredAt)
            SELECT NEWID(), CAST(CONCAT('00000000-0000-0000-0000-', RIGHT(CONCAT('000000000000', i / 20), 12)) AS uniqueidentifier),
                   NEWID(), 'AGREEMENT_SUBMITTED', NEWID(), NULL, DATEADD(second, i, SYSDATETIMEOFFSET())
            FROM n;
            INSERT INTO [vehicles].[VehicleAuditEntries] (Id, VehicleId, ActorUserId, Action, TargetResourceId, Details, OccurredAt)
            SELECT TOP (30) NEWID(), @vehicle, NEWID(), 'AGREEMENT_SUBMITTED', NEWID(), NULL, SYSDATETIMEOFFSET() FROM sys.all_objects;
            UPDATE STATISTICS [vehicles].[VehicleAuditEntries] WITH FULLSCAN;
            ALTER DATABASE SCOPED CONFIGURATION CLEAR PROCEDURE_CACHE;
            """, ("@vehicle", vehicleId));

        Assert.Equal(3, (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreement}/history", owner)).GetProperty("totalCount").GetInt32());

        // The cached plans of this database's history queries (the count and the page).
        var plans = await db.QueryAsync("""
            SELECT CONCAT(st.text, '||', CAST(qp.query_plan AS nvarchar(max)))
            FROM sys.dm_exec_query_stats qs
            CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
            CROSS APPLY sys.dm_exec_query_plan(qs.plan_handle) qp
            CROSS APPLY (SELECT CAST(value AS int) AS dbid FROM sys.dm_exec_plan_attributes(qs.plan_handle) WHERE attribute = 'dbid') pa
            WHERE pa.dbid = DB_ID() AND st.text LIKE '%FROM \[vehicles\].\[VehicleAuditEntries\]%' ESCAPE '\' AND st.text LIKE '%TargetResourceId%' AND st.text NOT LIKE '%INSERT%'
            """);
        Assert.Equal(2, plans.Count);
        foreach (var entry in plans)
        {
            var (sql, plan) = (entry[..entry.IndexOf("||", StringComparison.Ordinal)], entry[(entry.IndexOf("||", StringComparison.Ordinal) + 2)..]);
            var operators = System.Text.RegularExpressions.Regex.Matches(plan, "PhysicalOp=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
            output.WriteLine($"SQL: {sql}");
            output.WriteLine($"Operators: {string.Join(", ", operators)}");
            Assert.Contains("[IX_VehicleAuditEntries_VehicleId_OccurredAt]", plan, StringComparison.Ordinal);
            Assert.Contains("Index Seek", operators);
            Assert.DoesNotContain("Sort", operators);
            Assert.DoesNotContain("Clustered Index Scan", operators);
            Assert.DoesNotContain("Index Scan", operators);
            Assert.DoesNotContain("Table Scan", operators);
        }
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static string Platform(Guid vehicleId) => $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements";

    /// <summary>The detail at <paramref name="detailPath"/> and its <c>/history</c> answer the same status and error code.</summary>
    private async Task AssertSameAsDetailAsync(string detailPath, TestUser user, int status, string? code)
    {
        foreach (var path in new[] { detailPath, $"{detailPath}/history" })
        {
            var response = await db.SendAsync(HttpMethod.Get, path, user);
            Assert.True(status == (int)response.StatusCode, $"{path} for {user.Email}: {(int)response.StatusCode}");
            Assert.Equal(code, code is null ? null : await ErrorCodeAsync(response));
        }
    }

    private async Task<List<JsonElement>> HistoryAsync(string path, TestUser user) =>
        (await db.SendOkAsync(HttpMethod.Get, $"{path}?pageSize=100", user)).GetProperty("items").EnumerateArray().ToList();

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
        await db.SendOkAsync(HttpMethod.Post, $"{Platform(vehicleId)}/{agreementId}/verify", admin);
        return agreementId;
    }

    private async Task<string> ColumnAsync(Guid agreementId, string expression) =>
        (await db.QueryAsync($"SELECT {expression} FROM [vehicles].[VehicleOperatingAgreements] WHERE Id = @id", ("@id", agreementId))).Single();
}
