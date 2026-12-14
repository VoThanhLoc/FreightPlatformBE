using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// Operating agreement edge cases over HTTP and real SQL Server, pinned before client integration: submit and terminate
/// error mapping, the SQL filters of My Agreements (status as of today, role, paging), and the dates at which an agreement
/// starts and stops granting operator access in the SQL vehicle listing.
/// </summary>
public sealed class AgreementHardeningApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    /// <summary>The server's calendar: agreement dates are UTC calendar dates.</summary>
    private const string SqlToday = "CAST(SYSUTCDATETIME() AS date)";

    [SqlServerFact]
    public async Task Submit_and_terminate_errors_are_problem_details_with_stable_codes()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var draftId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }, 201)).GetProperty("id").GetGuid();

        // Submit: no relation 404 (agreement id irrelevant), unknown agreement 404, non-draft 422, past end date 422.
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/submit", await db.SignUpAsync(), null, 404, "Vehicle.NotFound");
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{Guid.NewGuid()}/submit", owner, null, 404, "Agreement.NotFound");
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/submit", owner);
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/submit", owner, null, 422, "Agreement.NotDraft");

        var endedId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = "2025-07-01", endDate = "2025-12-31" }, 201)).GetProperty("id").GetGuid();
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{endedId}/submit", owner, null, 422, "Agreement.AlreadyEnded");

        // Terminate: an over-long reason is rejected by model validation (400) before anything is loaded, even for a
        // caller with no relation; a control character is rejected by the domain (422) and changes nothing.
        var tooLong = new { reason = new string('x', 501) };
        Assert.Equal(400, (int)(await db.SendAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/terminate", owner, tooLong)).StatusCode);
        Assert.Equal(400, (int)(await db.SendAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/terminate", await db.SignUpAsync(), tooLong)).StatusCode);
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/terminate", owner, new { reason = "Ended\u0007" }, 422, "Agreement.ReasonInvalid");
        Assert.Equal("PENDING_VERIFICATION", (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{draftId}", owner)).GetProperty("status").GetString());

        // The reason is optional.
        var terminated = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/terminate", owner, new { });
        Assert.Equal("TERMINATED", terminated.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, terminated.GetProperty("terminationReason").ValueKind);
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/terminate", owner, new { reason = "Again." }, 422, "Agreement.NotTerminable");
    }

    [SqlServerFact]
    public async Task My_agreements_filters_role_and_status_as_of_today_and_pages_in_sql()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var me = await db.SignUpAsync();
        var lessor = await db.SignUpAsync();
        var leased = await db.RegisterVerifiedVehicleAsync(lessor, admin);
        object ToMe(string type) => new { agreementType = type, operatorType = "USER", operatorUserId = me.Id, startDate = Today };

        // As operator: an active one, one active past its end date (EXPIRED as of today), a draft and a terminated one.
        var active = await ActiveAgreementAsync(leased, lessor, admin, ToMe("SERVICE_CONTRACT"));
        var lapsed = await ActiveAgreementAsync(leased, lessor, admin, ToMe("SERVICE_CONTRACT"));
        await db.ExecuteSqlAsync("UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = DATEADD(day, 1, StartDate) WHERE Id = @id", ("@id", lapsed));
        var draft = (await db.SendOkAsync(HttpMethod.Post, Agreements(leased), lessor, ToMe("SERVICE_CONTRACT"), 201)).GetProperty("id").GetGuid();
        var ended = await ActiveAgreementAsync(leased, lessor, admin, ToMe("SERVICE_CONTRACT"));
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(leased)}/{ended}/terminate", me, new { reason = "No longer needed." });

        // As owner: one agreement granted on my own vehicle.
        var mine = await db.RegisterVerifiedVehicleAsync(me, admin);
        var granted = await ActiveAgreementAsync(mine, me, admin, new { agreementType = "LEASE", operatorType = "USER", operatorUserId = lessor.Id, startDate = Today });

        Assert.Equal([granted, ended, draft, lapsed, active], await IdsAsync("pageSize=100"));
        Assert.Equal([ended, draft, lapsed, active], await IdsAsync("role=OPERATOR"));
        Assert.Equal([granted], await IdsAsync("role=owner"));
        Assert.Equal([granted, active], await IdsAsync("status=ACTIVE"));
        Assert.Equal([lapsed], await IdsAsync("status=EXPIRED"));
        Assert.Equal([active], await IdsAsync("role=OPERATOR&status=active"));
        Assert.Equal([draft], await IdsAsync("status=DRAFT"));
        Assert.Equal([ended], await IdsAsync("status=TERMINATED"));
        Assert.Empty(await IdsAsync("status=REJECTED"));
        var expired = (await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?status=EXPIRED", me)).GetProperty("items")[0];
        Assert.Equal(("EXPIRED", false), (expired.GetProperty("status").GetString(), expired.GetProperty("canTerminate").GetBoolean()));

        // Paging: stable newest-first order, no item on two pages, totals reported.
        var first = await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?page=1&pageSize=2", me);
        Assert.Equal((1, 2, 5, 3), (first.GetProperty("page").GetInt32(), first.GetProperty("pageSize").GetInt32(), first.GetProperty("totalCount").GetInt32(), first.GetProperty("totalPages").GetInt32()));
        var pages = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            pages.AddRange(await IdsAsync($"page={page}&pageSize=2"));
        }

        Assert.Equal([granted, ended, draft, lapsed, active], pages);
        Assert.Empty(await IdsAsync("page=4&pageSize=2"));

        // Invalid filters: 400 with the module's codes.
        await AssertErrorAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?role=MANAGER", me, null, 400, "Agreement.RoleInvalid");
        await AssertErrorAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?status=OPEN", me, null, 400, "Agreement.StatusInvalid");
        foreach (var paging in new[] { "page=0", "pageSize=0", "pageSize=101" })
        {
            await AssertErrorAsync(HttpMethod.Get, $"/api/vehicle-operating-agreements?{paging}", me, null, 400, "Paging.Invalid");
        }

        Assert.Equal(401, (int)(await db.SendAsync(HttpMethod.Get, "/api/vehicle-operating-agreements", null)).StatusCode);
        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements", await db.SignUpAsync())).GetProperty("totalCount").GetInt32());

        async Task<List<Guid>> IdsAsync(string query) =>
            (await db.SendOkAsync(HttpMethod.Get, $"/api/vehicle-operating-agreements?{query}", me)).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("id").GetGuid()).ToList();
    }

    [SqlServerFact]
    public async Task An_active_agreement_grants_operator_access_only_from_its_start_date_through_its_end_date()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
        var startDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var leaseId = await ActiveAgreementAsync(vehicleId, owner, admin, new { agreementType = "LEASE", operatorType = "USER", operatorUserId = operatorUser.Id, startDate });

        // Verified but not started: ACTIVE on record and readable by its operator, but no vehicle access and no listing.
        var lease = await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{leaseId}", operatorUser);
        Assert.Equal(("ACTIVE", true), (lease.GetProperty("status").GetString(), lease.GetProperty("canTerminate").GetBoolean()));
        Assert.False(await OperatesAsync());

        // Started today (dates set directly: the API cannot move the clock).
        await SetDatesAsync($"{SqlToday}", null);
        Assert.True(await OperatesAsync());

        // Ends today: the end date is inclusive.
        await SetDatesAsync($"DATEADD(day, -3, {SqlToday})", SqlToday);
        Assert.True(await OperatesAsync());

        // Ended yesterday: EXPIRED as of today and no access any more.
        await SetDatesAsync($"DATEADD(day, -3, {SqlToday})", $"DATEADD(day, -1, {SqlToday})");
        Assert.False(await OperatesAsync());
        Assert.Equal("EXPIRED", (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{leaseId}", operatorUser)).GetProperty("status").GetString());

        Task<int> SetDatesAsync(string start, string? end) =>
            db.ExecuteSqlAsync($"UPDATE [vehicles].[VehicleOperatingAgreements] SET StartDate = {start}, EndDate = {end ?? "NULL"} WHERE Id = @id", ("@id", leaseId));

        // The single-vehicle check (aggregate in memory) and the SQL listing agree.
        async Task<bool> OperatesAsync()
        {
            var detail = await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", operatorUser);
            var listed = (await db.SendOkAsync(HttpMethod.Get, "/api/vehicles", operatorUser)).GetProperty("items").EnumerateArray().Any(v => v.GetProperty("id").GetGuid() == vehicleId);
            Assert.True(detail.IsSuccessStatusCode == listed, $"detail {(int)detail.StatusCode}, listed {listed}");
            if (detail.IsSuccessStatusCode)
            {
                Assert.Equal("OPERATOR", (await ReadAsync(detail)).GetProperty("relation").GetString());
            }
            else
            {
                Assert.Equal(404, (int)detail.StatusCode);
            }

            return listed;
        }
    }

    [SqlServerFact]
    public async Task A_draft_granted_before_a_transfer_cannot_be_submitted_and_never_reaches_the_review_queue()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var seller = await db.SignUpAsync();
        var buyer = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(seller, admin);
        object Contract() => new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today };
        var draftId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), seller, Contract(), 201)).GetProperty("id").GetGuid();

        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", seller, new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        // Seller: no relation to the vehicle any more (existing authorization). Buyer: manages it, but did not grant this draft.
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/submit", seller, null, 404, "Vehicle.NotFound");
        await AssertErrorAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{draftId}/submit", buyer, null, 422, "Agreement.OwnerChanged");

        var draft = await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{draftId}", buyer);
        Assert.Equal(("DRAFT", JsonValueKind.Null), (draft.GetProperty("status").GetString(), draft.GetProperty("submittedAt").ValueKind));
        var queue = await db.SendOkAsync(HttpMethod.Get, "/api/platform/vehicle-verifications/operating-agreements?pageSize=100", admin);
        Assert.DoesNotContain(queue.GetProperty("items").EnumerateArray(), i => i.GetProperty("item").GetProperty("id").GetGuid() == draftId);

        // The buyer's own agreement follows the unchanged workflow.
        var ownId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), buyer, Contract(), 201)).GetProperty("id").GetGuid();
        Assert.Equal("PENDING_VERIFICATION", (await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{ownId}/submit", buyer)).GetProperty("status").GetString());
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private async Task AssertErrorAsync(HttpMethod method, string path, TestUser user, object? body, int status, string code)
    {
        var response = await db.SendAsync(method, path, user, body);
        Assert.Equal((status, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
    }

    private async Task<Guid> ActiveAgreementAsync(Guid vehicleId, TestUser owner, TestUser admin, object request)
    {
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, request, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        return agreementId;
    }
}
