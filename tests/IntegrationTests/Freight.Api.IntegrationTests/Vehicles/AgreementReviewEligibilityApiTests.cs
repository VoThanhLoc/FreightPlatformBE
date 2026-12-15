using System.Text.Json;
using Freight.Api.IntegrationTests.Organizations;
using Freight.Api.IntegrationTests.SqlServer;
using static Freight.Api.IntegrationTests.Vehicles.VehiclesDatabaseFixture;

namespace Freight.Api.IntegrationTests.Vehicles;

/// <summary>
/// <c>canReview</c> on the platform agreement queue and review detail over HTTP and real SQL Server: computed for the
/// authenticated <c>PLATFORM_ADMIN</c> with the rule verify and reject enforce, identical in both endpoints, independent of
/// status, and never a substitute for the verify and reject checks, which stay authoritative.
/// </summary>
public sealed class AgreementReviewEligibilityApiTests(VehiclesDatabaseFixture db) : IClassFixture<VehiclesDatabaseFixture>
{
    private const string Platform = "/api/platform/vehicle-verifications";

    [SqlServerFact]
    public async Task Admins_who_are_parties_get_false_and_are_refused_while_an_unrelated_admin_gets_true_and_reviews()
    {
        var reviewer = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var ownerOrganization = await db.Inner.CreateOrganizationAsync(owner);
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, reviewer, ownerOrganization);
        var carrierOwner = await db.SignUpAsync();
        var carrier = await db.Inner.CreateOrganizationAsync(carrierOwner);
        var verifyId = await SubmittedAsync(vehicleId, owner, new { agreementType = "SERVICE_CONTRACT", operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate = Today });
        var rejectId = await SubmittedAsync(vehicleId, owner, new { agreementType = "SERVICE_CONTRACT", operatorType = "ORGANIZATION", operatorOrganizationId = carrier, startDate = Today });

        // Platform admins who are, or belong to, a party: the creator's organization (as ADMIN) and the operator (as DRIVER).
        var ineligible = new (string Name, TestUser User)[]
        {
            ("owner organization ADMIN", await GrantPlatformAdminAsync((await db.Inner.AddMemberAsync(ownerOrganization, owner, "ADMIN")).User)),
            ("operator organization DRIVER", await GrantPlatformAdminAsync((await db.Inner.AddMemberAsync(carrier, carrierOwner, "DRIVER")).User)),
            ("owner and creator", await GrantPlatformAdminAsync(owner)),
        };

        foreach (var (name, admin) in ineligible)
        {
            foreach (var agreementId in new[] { verifyId, rejectId })
            {
                Assert.False(await ReportedAsync(vehicleId, agreementId, admin), name);
            }

            await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, verifyId)}/verify", admin, 403, "Verification.SelfVerification");
            await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, rejectId)}/reject", admin, 403, "Verification.SelfVerification", new { reason = "Self review." });
        }

        Assert.Equal("PENDING_VERIFICATION", await StatusAsync(vehicleId, verifyId, reviewer));
        Assert.Equal("PENDING_VERIFICATION", await StatusAsync(vehicleId, rejectId, reviewer));

        // The unrelated admin is eligible for both and both mutations succeed.
        Assert.True(await ReportedAsync(vehicleId, verifyId, reviewer));
        Assert.True(await ReportedAsync(vehicleId, rejectId, reviewer));
        var verified = await db.SendOkAsync(HttpMethod.Post, $"{Detail(vehicleId, verifyId)}/verify", reviewer);
        Assert.Equal(("ACTIVE", reviewer.Id), (verified.GetProperty("status").GetString(), verified.GetProperty("verifiedByUserId").GetGuid()));
        var rejected = await db.SendOkAsync(HttpMethod.Post, $"{Detail(vehicleId, rejectId)}/reject", reviewer, new { reason = "Contract missing." });
        Assert.Equal(("REJECTED", "Contract missing."), (rejected.GetProperty("status").GetString(), rejected.GetProperty("rejectionReason").GetString()));
    }

    [SqlServerFact]
    public async Task Eligibility_comes_from_the_access_token_and_ignores_identities_in_the_request()
    {
        var reviewer = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorAdmin = await db.SignUpPlatformAdminAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, reviewer);
        var agreementId = await SubmittedAsync(vehicleId, owner, new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorAdmin.Id, startDate = Today });

        // Naming another user in the query string or the body changes nothing.
        foreach (var (admin, other, expected) in new[] { (reviewer, operatorAdmin, true), (operatorAdmin, reviewer, false) })
        {
            var detail = await db.SendOkAsync(HttpMethod.Get, $"{Detail(vehicleId, agreementId)}?userId={other.Id}&reviewerId={other.Id}", admin);
            Assert.Equal(expected, detail.GetProperty("canReview").GetBoolean());
            var queue = await db.SendOkAsync(HttpMethod.Get, $"{Platform}/operating-agreements?pageSize=100&userId={other.Id}", admin);
            Assert.Equal(expected, Entry(queue, agreementId).GetProperty("canReview").GetBoolean());
        }

        await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/reject?userId={reviewer.Id}", operatorAdmin, 403, "Verification.SelfVerification", new { reason = "Spoofed.", userId = reviewer.Id });
        await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/verify?userId={reviewer.Id}", operatorAdmin, 403, "Verification.SelfVerification");
        Assert.Equal("PENDING_VERIFICATION", await StatusAsync(vehicleId, agreementId, reviewer));
    }

    [SqlServerFact]
    public async Task Non_pending_agreements_do_not_become_reviewable_for_an_eligible_admin()
    {
        var reviewer = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, reviewer);
        var request = new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today };
        var draftId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, request, 201)).GetProperty("id").GetGuid();
        var activeId = await SubmittedAsync(vehicleId, owner, request);
        var rejectedId = await SubmittedAsync(vehicleId, owner, request);
        await db.SendOkAsync(HttpMethod.Post, $"{Detail(vehicleId, activeId)}/verify", reviewer);
        await db.SendOkAsync(HttpMethod.Post, $"{Detail(vehicleId, rejectedId)}/reject", reviewer, new { reason = "Contract missing." });

        foreach (var (agreementId, status) in new[] { (draftId, "DRAFT"), (activeId, "ACTIVE"), (rejectedId, "REJECTED") })
        {
            // The reviewer is still eligible, the status says it is not pending, and both mutations are refused.
            var detail = await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), reviewer);
            Assert.Equal((status, true), (detail.GetProperty("item").GetProperty("status").GetString(), detail.GetProperty("canReview").GetBoolean()));
            await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/verify", reviewer, 422, "Agreement.NotPending");
            await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/reject", reviewer, 422, "Agreement.NotPending", new { reason = "Again." });
            Assert.Equal(status, await StatusAsync(vehicleId, agreementId, reviewer));
        }

        var queue = await db.SendOkAsync(HttpMethod.Get, $"{Platform}/operating-agreements?pageSize=100", reviewer);
        Assert.DoesNotContain(queue.GetProperty("items").EnumerateArray(), i => new[] { draftId, activeId, rejectedId }.Contains(Item(i).GetProperty("id").GetGuid()));
    }

    [SqlServerFact]
    public async Task Non_admins_are_refused_everywhere_and_existence_stays_hidden()
    {
        var reviewer = await db.SignUpPlatformAdminAsync();
        var owner = await db.SignUpAsync();
        var operatorUser = await db.SignUpAsync();
        var vehicleId = await db.RegisterVerifiedVehicleAsync(owner, reviewer);
        var agreementId = await SubmittedAsync(vehicleId, owner, new { agreementType = "SERVICE_CONTRACT", operatorType = "USER", operatorUserId = operatorUser.Id, startDate = Today });
        var unknown = Guid.CreateVersion7();

        foreach (var user in new[] { owner, operatorUser, await db.SignUpAsync() })
        {
            foreach (var (method, path, body) in Endpoints(vehicleId, agreementId).Concat(Endpoints(unknown, unknown)))
            {
                Assert.Equal(403, (int)(await db.SendAsync(method, path, user, body)).StatusCode);
            }
        }

        foreach (var (method, path, body) in Endpoints(vehicleId, agreementId))
        {
            Assert.Equal(401, (int)(await db.SendAsync(method, path, user: null, body)).StatusCode);
        }

        // The admin still gets the existing 404s, and the agreement is untouched.
        await AssertErrorAsync(HttpMethod.Get, Detail(unknown, agreementId), reviewer, 404, "Vehicle.NotFound");
        await AssertErrorAsync(HttpMethod.Get, Detail(vehicleId, unknown), reviewer, 404, "Agreement.NotFound");
        await AssertErrorAsync(HttpMethod.Post, $"{Detail(vehicleId, unknown)}/verify", reviewer, 404, "Agreement.NotFound");
        Assert.True(await ReportedAsync(vehicleId, agreementId, reviewer));
        Assert.Equal("PENDING_VERIFICATION", await StatusAsync(vehicleId, agreementId, reviewer));
    }

    private static IEnumerable<(HttpMethod Method, string Path, object? Body)> Endpoints(Guid vehicleId, Guid agreementId) =>
    [
        (HttpMethod.Get, $"{Platform}/operating-agreements", null),
        (HttpMethod.Get, Detail(vehicleId, agreementId), null),
        (HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/verify", null),
        (HttpMethod.Post, $"{Detail(vehicleId, agreementId)}/reject", new { reason = "No." }),
    ];

    private static string Agreements(Guid vehicleId) => $"/api/vehicles/{vehicleId}/operating-agreements";

    private static string Detail(Guid vehicleId, Guid agreementId) => $"{Platform}/vehicles/{vehicleId}/operating-agreements/{agreementId}";

    private static JsonElement Item(JsonElement entry) => entry.GetProperty("item");

    private static JsonElement Entry(JsonElement queue, Guid agreementId) =>
        queue.GetProperty("items").EnumerateArray().Single(i => Item(i).GetProperty("id").GetGuid() == agreementId);

    /// <summary>The flag from the detail, asserting the queue entry is byte-for-byte the same for this admin.</summary>
    private async Task<bool> ReportedAsync(Guid vehicleId, Guid agreementId, TestUser admin)
    {
        var detail = await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), admin);
        var queue = await db.SendOkAsync(HttpMethod.Get, $"{Platform}/operating-agreements?pageSize=100", admin);
        Assert.Equal(Entry(queue, agreementId).GetRawText(), detail.GetRawText());
        return detail.GetProperty("canReview").GetBoolean();
    }

    private async Task<string?> StatusAsync(Guid vehicleId, Guid agreementId, TestUser admin) =>
        Item(await db.SendOkAsync(HttpMethod.Get, Detail(vehicleId, agreementId), admin)).GetProperty("status").GetString();

    private async Task<Guid> SubmittedAsync(Guid vehicleId, TestUser owner, object request)
    {
        var agreementId = (await db.SendOkAsync(HttpMethod.Post, Agreements(vehicleId), owner, request, 201)).GetProperty("id").GetGuid();
        await db.SendOkAsync(HttpMethod.Post, $"{Agreements(vehicleId)}/{agreementId}/submit", owner);
        return agreementId;
    }

    /// <summary>Grants an existing account the global PLATFORM_ADMIN role (the same SQL as <c>SignUpPlatformAdminAsync</c>).</summary>
    private async Task<TestUser> GrantPlatformAdminAsync(TestUser user)
    {
        await db.ExecuteSqlAsync("""
            INSERT INTO [identity].[UserRoles] (UserId, RoleId, AssignedAt, AssignedByUserId)
            SELECT @user, r.Id, SYSDATETIMEOFFSET(), NULL FROM [identity].[Roles] r WHERE r.Code = 'PLATFORM_ADMIN'
            """, ("@user", user.Id));
        return user;
    }

    private async Task AssertErrorAsync(HttpMethod method, string path, TestUser user, int status, string code, object? body = null)
    {
        var response = await db.SendAsync(method, path, user, body);
        Assert.Equal((status, code), ((int)response.StatusCode, await ErrorCodeAsync(response)));
    }
}
