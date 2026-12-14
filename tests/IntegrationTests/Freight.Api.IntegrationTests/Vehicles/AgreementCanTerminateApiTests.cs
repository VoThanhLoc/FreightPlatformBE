using System.Data.Common;
using System.Net.Http.Headers;
using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Vehicles.Infrastructure.Persistence;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// <c>AgreementDto.canTerminate</c> over HTTP and real SQL Server: computed per caller in every response that carries an
/// agreement (including the SQL projection behind the cross-vehicle and review listings), consistent with what
/// <c>POST …/terminate</c> then does, and never a substitute for that endpoint's own checks.
/// </summary>
public sealed class AgreementCanTerminateApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    [SqlServerFact]
    public async Task Organization_parties_see_canTerminate_exactly_where_terminate_is_allowed()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var ownerOrganization = await db.Inner.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin, ownerOrganization);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);

        // Create and submit responses: the managing organization's OWNER may terminate a draft and a pending agreement.
        var created = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/operating-agreements", owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate = Today }, 201);
        Assert.Equal(("DRAFT", true), (created.GetProperty("status").GetString(), CanTerminate(created)));
        var agreementId = created.GetProperty("id").GetGuid();
        var submitted = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        Assert.Equal(("PENDING_VERIFICATION", true), (submitted.GetProperty("status").GetString(), CanTerminate(submitted)));

        // The platform reviewer is no party: the queue and the verify response report false.
        var queue = await db.SendOkAsync(HttpMethod.Get, "/api/platform/vehicle-verifications/operating-agreements?pageSize=100", admin);
        var queued = queue.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("item").GetProperty("id").GetGuid() == agreementId);
        Assert.False(CanTerminate(queued.GetProperty("item")));
        var verified = await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        Assert.Equal(("ACTIVE", false), (verified.GetProperty("status").GetString(), CanTerminate(verified)));

        var callers = new List<(string Name, TestUser User, bool Expected, int RefusedStatus)>
        {
            ("owner OWNER", owner, true, 0),
            ("owner ADMIN", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "ADMIN")).User, true, 0),
            ("owner MANAGER", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "MANAGER")).User, false, 403),
            ("owner DISPATCHER", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "DISPATCHER")).User, false, 403),
            ("owner ACCOUNTANT", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "ACCOUNTANT")).User, false, 403),
            ("owner DRIVER", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "DRIVER")).User, false, 403),
            ("owner MEMBER", (await db.Inner.AddMemberAsync(ownerOrganization, owner, "MEMBER")).User, false, 403),
            ("carrier OWNER", carrierOwner, true, 0),
            ("carrier ADMIN", (await db.Inner.AddMemberAsync(carrier, carrierOwner, "ADMIN")).User, true, 0),
            ("carrier DISPATCHER", (await db.Inner.AddMemberAsync(carrier, carrierOwner, "DISPATCHER")).User, false, 403),
            ("carrier DRIVER", (await db.Inner.AddMemberAsync(carrier, carrierOwner, "DRIVER")).User, false, 403),
            ("unrelated", await db.SignUpAsync(), false, 404),
            ("platform admin", admin, false, 404),
        };

        foreach (var (name, user, expected, refusedStatus) in callers)
        {
            var reported = await ReportedAsync(vehicleId, agreementId, user);
            Assert.True(!expected || reported.Count == 3, $"{name}: {string.Join(", ", reported.Select(r => r.Source))}");
            Assert.All(reported, r => Assert.True(r.CanTerminate == expected, $"{name} / {r.Source}"));
            if (!expected)
            {
                // Terminate stays authoritative for a caller told canTerminate=false.
                var refused = await db.SendAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/terminate", user, new { reason = "Not allowed." });
                Assert.True(refusedStatus == (int)refused.StatusCode, $"{name}: {(int)refused.StatusCode}");
            }
        }

        // Inactive parties: the carrier suspended, then the owning organization suspended.
        var carrierAdmin = callers.Single(c => c.Name == "carrier ADMIN").User;
        await SetOrganizationStatusAsync(carrier, "SUSPENDED");
        Assert.All(await ReportedAsync(vehicleId, agreementId, carrierAdmin), r => Assert.False(r.CanTerminate, r.Source));
        await AssertRefusedAsync(vehicleId, agreementId, carrierAdmin, 422, "Vehicle.PartyNotActive");
        await SetOrganizationStatusAsync(carrier, "ACTIVE");

        await SetOrganizationStatusAsync(ownerOrganization, "SUSPENDED");
        Assert.All(await ReportedAsync(vehicleId, agreementId, owner), r => Assert.False(r.CanTerminate, r.Source));
        await AssertRefusedAsync(vehicleId, agreementId, owner, 422, "Vehicle.PartyNotActive");
        await SetOrganizationStatusAsync(ownerOrganization, "ACTIVE");

        // The terminate response itself: terminated, so no longer terminable.
        var terminated = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/terminate", carrierAdmin, new { reason = "Contract ended." });
        Assert.Equal(("TERMINATED", false), (terminated.GetProperty("status").GetString(), CanTerminate(terminated)));
        Assert.All(await ReportedAsync(vehicleId, agreementId, owner), r => Assert.False(r.CanTerminate, r.Source));
        await AssertRefusedAsync(vehicleId, agreementId, owner, 422, "Agreement.NotTerminable");
    }

    [SqlServerFact]
    public async Task After_a_transfer_the_previous_owner_may_still_terminate_its_agreement_without_regaining_the_vehicle()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var seller = await db.SignUpAsync();
        var buyer = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(seller, admin);
        var leaseId = await ActiveAgreementAsync(vehicleId, seller, admin, new { agreementType = "LEASE", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today });

        var transfer = await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/ownerships/transfers", seller,
            new { newOwnerType = "USER", newOwnerUserId = buyer.Id, transferDate = Today }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/ownerships/{transfer.GetProperty("id").GetGuid()}/verify", admin);

        // The seller has no access to the vehicle any more...
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", seller)).StatusCode);

        // ...but as the agreement's owner party it may still terminate it, and every response it can read says so.
        // The cross-vehicle listing computes this from the SQL projection of the new managing party.
        var sellerView = await ReportedAsync(vehicleId, leaseId, seller);
        Assert.Contains(sellerView, r => r.Source == "my-agreements");
        Assert.All(sellerView, r => Assert.True(r.CanTerminate, r.Source));

        // The new managing party (no relation to the agreement) and the operator may terminate it too.
        Assert.All(await ReportedAsync(vehicleId, leaseId, buyer), r => Assert.True(r.CanTerminate, r.Source));
        var operatorView = await ReportedAsync(vehicleId, leaseId, operatorUser);
        Assert.Contains(operatorView, r => r.Source == "my-agreements");
        Assert.All(operatorView, r => Assert.True(r.CanTerminate, r.Source));

        var terminated = await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{leaseId}/terminate", seller, new { reason = "Vehicle sold." });
        Assert.Equal(("TERMINATED", false), (terminated.GetProperty("status").GetString(), CanTerminate(terminated)));
        Assert.Equal(404, (int)(await db.SendAsync(HttpMethod.Get, $"/api/vehicles/{vehicleId}", seller)).StatusCode);
    }

    [SqlServerFact]
    public async Task Rejected_expired_and_decommissioned_agreements_are_not_terminable()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);

        // REJECTED.
        var rejected = await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner,
            new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today }, 201);
        var rejectedId = rejected.GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{rejectedId}/submit", owner);
        var review = await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{rejectedId}/reject", admin, new { reason = "Missing contract." });
        Assert.Equal(("REJECTED", false), (review.GetProperty("status").GetString(), CanTerminate(review)));
        Assert.All(await ReportedAsync(vehicleId, rejectedId, owner), r => Assert.False(r.CanTerminate, r.Source));
        await AssertRefusedAsync(vehicleId, rejectedId, owner, 422, "Agreement.NotTerminable");

        // EXPIRED as of today: an active agreement whose end date has passed (set directly: the API takes no past end date).
        var expiredId = await ActiveAgreementAsync(vehicleId, owner, admin, new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today });
        await db.ExecuteSqlAsync("UPDATE [vehicles].[VehicleOperatingAgreements] SET EndDate = DATEADD(day, 1, StartDate) WHERE Id = @id", ("@id", expiredId));
        var expiredView = await ReportedAsync(vehicleId, expiredId, owner);
        Assert.Equal(3, expiredView.Count);
        Assert.All(expiredView, r => Assert.False(r.CanTerminate, r.Source));
        Assert.Equal("EXPIRED", (await db.SendOkAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{expiredId}", owner)).GetProperty("status").GetString());
        await AssertRefusedAsync(vehicleId, expiredId, owner, 422, "Agreement.NotTerminable");

        // DECOMMISSIONED vehicle: its open agreements end, nothing is terminable, terminate is refused first by the vehicle state.
        var openId = await ActiveAgreementAsync(vehicleId, owner, admin, new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today });
        Assert.All(await ReportedAsync(vehicleId, openId, owner), r => Assert.True(r.CanTerminate, r.Source));
        await db.SendOkAsync(HttpMethod.Post, $"/api/vehicles/{vehicleId}/status", owner, new { status = "DECOMMISSIONED" });
        foreach (var user in new[] { owner, operatorUser })
        {
            Assert.All(await ReportedAsync(vehicleId, openId, user), r => Assert.False(r.CanTerminate, r.Source));
        }

        await AssertRefusedAsync(vehicleId, openId, owner, 422, "Vehicle.Decommissioned");
    }

    [SqlServerFact]
    public async Task Listings_compute_canTerminate_without_a_query_per_agreement()
    {
        var admin = await db.SignUpPlatformAdminAsync();
        var operatorUser = await db.SignUpAsync();
        var counter = new CommandCounter();
        await using var counted = db.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<VehiclesDbContext>(options => options.AddInterceptors(counter))));

        async Task<int> CommandsForMyAgreementsAsync(int expectedCount)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/vehicle-operating-agreements?pageSize=100");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", operatorUser.AccessToken);
            counter.Reset();
            var response = await counted.CreateClient().SendAsync(request);
            var page = await ReadAsync(response);
            Assert.Equal(expectedCount, page.GetProperty("totalCount").GetInt32());
            Assert.All(page.GetProperty("items").EnumerateArray(), a => Assert.True(CanTerminate(a)));
            return counter.Count;
        }

        // One agreement, then six agreements on six vehicles with six different managing parties.
        for (var i = 0; i < 6; i++)
        {
            var owner = await db.SignUpAsync();
            var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, admin);
            await ActiveAgreementAsync(vehicleId, owner, admin, new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today });
            if (i == 0)
            {
                counter.Single = await CommandsForMyAgreementsAsync(1);
            }
        }

        var many = await CommandsForMyAgreementsAsync(6);
        Assert.True(counter.Single > 0, "The interceptor saw no command.");
        Assert.Equal(counter.Single, many);
    }

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static bool CanTerminate(JsonElement agreement) => agreement.GetProperty("canTerminate").GetBoolean();

    /// <summary>The agreement as the caller reads it from each endpoint that returns it to them: detail, vehicle list, My Agreements.</summary>
    private async Task<List<(string Source, bool CanTerminate)>> ReportedAsync(Guid vehicleId, Guid agreementId, TestUser user)
    {
        var reported = new List<(string, bool)>();
        var detail = await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}/{agreementId}", user);
        if (detail.IsSuccessStatusCode)
        {
            reported.Add(("detail", CanTerminate(await ReadAsync(detail))));
        }

        var list = await db.SendAsync(HttpMethod.Get, $"{Agreements(vehicleId)}?pageSize=100", user);
        if (list.IsSuccessStatusCode)
        {
            reported.AddRange((await ReadAsync(list)).GetProperty("items").EnumerateArray()
                .Where(a => a.GetProperty("id").GetGuid() == agreementId)
                .Select(a => ("vehicle-list", CanTerminate(a))));
        }

        var mine = await db.SendOkAsync(HttpMethod.Get, "/api/vehicle-operating-agreements?pageSize=100", user);
        reported.AddRange(mine.GetProperty("items").EnumerateArray()
            .Where(a => a.GetProperty("id").GetGuid() == agreementId)
            .Select(a => ("my-agreements", CanTerminate(a))));
        return reported;
    }

    private async Task AssertRefusedAsync(Guid vehicleId, Guid agreementId, TestUser user, int status, string code)
    {
        var response = await db.SendAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/terminate", user, new { reason = "Attempt." });
        Assert.Equal((status, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
    }

    private async Task<Guid> ActiveAgreementAsync(Guid vehicleId, TestUser owner, TestUser admin, object request)
    {
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, request, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        await db.SendOkAsync(HttpMethod.Post, $"/api/platform/vehicle-verifications/vehicles/{vehicleId}/operating-agreements/{agreementId}/verify", admin);
        return agreementId;
    }

    private Task<int> SetOrganizationStatusAsync(Guid organizationId, string status) =>
        db.ExecuteSqlAsync("UPDATE [organizations].[Organizations] SET Status = @status WHERE Id = @id", ("@status", status), ("@id", organizationId));

    /// <summary>Counts the SQL commands <c>VehiclesDbContext</c> executes.</summary>
    private sealed class CommandCounter : DbCommandInterceptor
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public int Single { get; set; }

        public void Reset() => Interlocked.Exchange(ref _count, 0);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _count);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
