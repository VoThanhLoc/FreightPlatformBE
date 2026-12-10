using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;

namespace Freight.Api.IntegrationTests.Organizations;

/// <summary>Security audit cases (BE-06): concurrency, cross-organization tampering, global-role bypass and secret leakage.</summary>
public sealed class OrganizationsSecurityTests(OrganizationsDatabaseFixture db) : IClassFixture<OrganizationsDatabaseFixture>
{
    private static string? ErrorCode(string body) =>
        string.IsNullOrEmpty(body) ? null : JsonDocument.Parse(body).RootElement.TryGetProperty("errorCode", out var code) ? code.GetString() : null;

    [SqlServerFact]
    public async Task Concurrent_acceptances_of_one_token_create_exactly_one_membership()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var recipient = await db.SignUpAsync();
        var created = await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, new { email = recipient.Email, roles = new[] { "DRIVER" } }, 201);
        var token = created.GetProperty("token").GetString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => db.SendAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, new { token })));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 200));
        foreach (var failed in responses.Where(r => (int)r.StatusCode != 200))
        {
            var code = ErrorCode(await failed.Content.ReadAsStringAsync());
            Assert.Contains(code, new[] { "Invitation.AlreadyAccepted", "Organization.ConcurrentModification", "OrganizationMember.AlreadyMember" });
        }

        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationMembers] WHERE OrganizationId = @o AND UserId = @u", ("@o", organizationId), ("@u", recipient.Id)));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationAuditLog] WHERE OrganizationId = @o AND Action = 'MEMBER_JOINED'", ("@o", organizationId)));
    }

    [SqlServerFact]
    public async Task Concurrent_ownership_transfers_leave_exactly_one_owner()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var (_, firstAdmin) = await db.AddMemberAsync(organizationId, owner, "ADMIN");
        var (_, secondAdmin) = await db.AddMemberAsync(organizationId, owner, "ADMIN");
        var path = $"/api/organizations/{organizationId}/ownership-transfer";

        var responses = await Task.WhenAll(
            db.SendAsync(HttpMethod.Post, path, owner, new { newOwnerMemberId = firstAdmin }),
            db.SendAsync(HttpMethod.Post, path, owner, new { newOwnerMemberId = secondAdmin }));

        Assert.Equal(1, responses.Count(r => (int)r.StatusCode == 200));
        var failure = responses.Single(r => (int)r.StatusCode != 200);
        Assert.Contains(ErrorCode(await failure.Content.ReadAsStringAsync()), new[] { "Organization.ConcurrentModification", "Organization.NotOwner", "Organization.Forbidden" });
        Assert.Equal(["1"], await ActiveOwnerCountAsync(organizationId));
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationAuditLog] WHERE OrganizationId = @o AND Action = 'OWNERSHIP_TRANSFERRED'", ("@o", organizationId)));
    }

    [SqlServerFact]
    public async Task Concurrent_removal_and_role_change_of_one_member_never_both_commit()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var (admin, _) = await db.AddMemberAsync(organizationId, owner, "ADMIN");
        var (_, driverMemberId) = await db.AddMemberAsync(organizationId, owner, "DRIVER");
        var member = $"/api/organizations/{organizationId}/members/{driverMemberId}";

        var responses = await Task.WhenAll(
            db.SendAsync(HttpMethod.Delete, member, owner),
            db.SendAsync(HttpMethod.Put, $"{member}/roles/DISPATCHER", admin));

        var removed = (int)responses[0].StatusCode == 200;
        var assigned = (int)responses[1].StatusCode == 200;
        Assert.True(removed || assigned, "At least one of the two changes must succeed.");
        foreach (var failed in responses.Where(r => (int)r.StatusCode != 200))
        {
            // Lost the race (409) or ran after the removal (the member is no longer current: 404).
            Assert.Contains(ErrorCode(await failed.Content.ReadAsStringAsync()), new[] { "Organization.ConcurrentModification", "OrganizationMember.NotFound" });
        }

        var status = Assert.Single(await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationMembers] WHERE Id = @m", ("@m", driverMemberId)));
        var roles = await db.QueryAsync("""
            SELECT r.Code FROM [organizations].[OrganizationMemberRoles] mr JOIN [organizations].[OrganizationRoles] r ON r.Id = mr.OrganizationRoleId
            WHERE mr.OrganizationMemberId = @m ORDER BY r.Code
            """, ("@m", driverMemberId));
        var audit = await db.QueryAsync(
            "SELECT Action FROM [organizations].[OrganizationAuditLog] WHERE OrganizationId = @o AND TargetResourceId = @m AND Action <> 'MEMBER_JOINED' ORDER BY Action",
            ("@o", organizationId), ("@m", driverMemberId));

        // Every committed change is complete and audited; a rejected one left nothing behind.
        Assert.Equal(removed ? "REMOVED" : "ACTIVE", status);
        Assert.Equal(assigned ? ["DISPATCHER", "DRIVER"] : ["DRIVER"], roles);
        Assert.Equal(new[] { removed ? "MEMBER_REMOVED" : null, assigned ? "ROLE_ASSIGNED" : null }.OfType<string>().Order(StringComparer.Ordinal), audit);
    }

    [SqlServerFact]
    public async Task Platform_admin_without_membership_gets_no_organization_access()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var platformAdmin = await db.SignUpAsync();
        await db.ExecuteSqlAsync("""
            INSERT INTO [identity].[UserRoles] (UserId, RoleId, AssignedAt, AssignedByUserId)
            SELECT @user, r.Id, SYSDATETIMEOFFSET(), NULL FROM [identity].[Roles] r WHERE r.Code = 'PLATFORM_ADMIN'
            """, ("@user", platformAdmin.Id));

        var me = await db.SendOkAsync(HttpMethod.Get, "/api/auth/me", platformAdmin);
        Assert.Contains("PLATFORM_ADMIN", me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        foreach (var path in new[] { "", "/members", "/roles", "/invitations", "/documents", "/addresses" })
        {
            var response = await db.SendAsync(HttpMethod.Get, $"/api/organizations/{organizationId}{path}", platformAdmin);
            Assert.Equal(404, (int)response.StatusCode);
            Assert.Equal("Organization.NotFound", ErrorCode(await response.Content.ReadAsStringAsync()));
        }

        Assert.Equal(0, (await db.SendOkAsync(HttpMethod.Get, "/api/organizations", platformAdmin)).GetProperty("totalCount").GetInt32());
    }

    [SqlServerFact]
    public async Task Child_resource_ids_of_another_organization_are_not_reachable_through_ones_own_organization()
    {
        // Organization B with one of every child resource.
        var ownerB = await db.SignUpAsync();
        var orgB = await db.CreateOrganizationAsync(ownerB);
        var (_, memberB) = await db.AddMemberAsync(orgB, ownerB, "DRIVER");
        var invitationB = (await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{orgB}/invitations", ownerB, new { email = $"b.{Guid.NewGuid():N}@example.com" }, 201))
            .GetProperty("invitation").GetProperty("id").GetGuid();
        var documentB = (await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{orgB}/documents", ownerB, new { documentType = "OTHER", originalFileName = "b.pdf", contentType = "application/pdf", fileSize = 10 }, 201))
            .GetProperty("id").GetGuid();
        var addressB = (await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{orgB}/addresses", ownerB, new { addressType = "OFFICE", addressLine1 = "B street", city = "Hanoi", countryCode = "VN" }, 201))
            .GetProperty("id").GetGuid();

        // OWNER of organization A uses B's child ids under A's route.
        var ownerA = await db.SignUpAsync();
        var a = $"/api/organizations/{await db.CreateOrganizationAsync(ownerA)}";
        var address = new { addressType = "OFFICE", addressLine1 = "Hijack", city = "X", countryCode = "VN" };
        foreach (var (method, path, body, expected) in new (HttpMethod, string, object?, string)[]
        {
            (HttpMethod.Get, $"{a}/members/{memberB}", null, "OrganizationMember.NotFound"),
            (HttpMethod.Post, $"{a}/members/{memberB}/suspend", null, "OrganizationMember.NotFound"),
            (HttpMethod.Post, $"{a}/members/{memberB}/reactivate", null, "OrganizationMember.NotFound"),
            (HttpMethod.Delete, $"{a}/members/{memberB}", null, "OrganizationMember.NotFound"),
            (HttpMethod.Put, $"{a}/members/{memberB}/roles/MANAGER", null, "OrganizationMember.NotFound"),
            (HttpMethod.Delete, $"{a}/members/{memberB}/roles/DRIVER", null, "OrganizationMember.NotFound"),
            (HttpMethod.Post, $"{a}/ownership-transfer", new { newOwnerMemberId = memberB }, "OrganizationMember.NotFound"),
            (HttpMethod.Post, $"{a}/invitations/{invitationB}/revoke", null, "Invitation.NotFound"),
            (HttpMethod.Get, $"{a}/documents/{documentB}", null, "Document.NotFound"),
            (HttpMethod.Post, $"{a}/documents/{documentB}/archive", null, "Document.NotFound"),
            (HttpMethod.Get, $"{a}/addresses/{addressB}", null, "Address.NotFound"),
            (HttpMethod.Put, $"{a}/addresses/{addressB}", address, "Address.NotFound"),
            (HttpMethod.Delete, $"{a}/addresses/{addressB}", null, "Address.NotFound"),
        })
        {
            var response = await db.SendAsync(method, path, ownerA, body);
            var content = await response.Content.ReadAsStringAsync();
            Assert.True((int)response.StatusCode == 404, $"{method} {path}: {(int)response.StatusCode} {content}");
            Assert.Equal(expected, ErrorCode(content));
        }

        // B's resources are untouched.
        Assert.Equal(["ACTIVE"], await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationMembers] WHERE Id = @id", ("@id", memberB)));
        Assert.Equal(["PENDING"], await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationInvitations] WHERE Id = @id", ("@id", invitationB)));
        Assert.Equal(["PENDING_UPLOAD"], await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationDocuments] WHERE Id = @id", ("@id", documentB)));
        Assert.Equal(["B street"], await db.QueryAsync("SELECT AddressLine1 FROM [organizations].[OrganizationAddresses] WHERE Id = @id", ("@id", addressB)));
        Assert.Equal(["0"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationMemberRoles] mr JOIN [organizations].[OrganizationRoles] r ON r.Id = mr.OrganizationRoleId WHERE mr.OrganizationMemberId = @id AND r.Code = 'MANAGER'", ("@id", memberB)));
    }

    [SqlServerFact]
    public async Task Tokens_hashes_and_internal_fields_never_appear_in_responses_or_logs()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var recipient = await db.SignUpAsync();
        var org = $"/api/organizations/{organizationId}";

        var createResponse = await db.SendAsync(HttpMethod.Post, $"{org}/invitations", owner, new { email = recipient.Email });
        var createBody = await createResponse.Content.ReadAsStringAsync();
        var token = JsonDocument.Parse(createBody).RootElement.GetProperty("token").GetString()!;
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(token));
        string[] hashForms = [Convert.ToHexString(hash), Convert.ToHexString(hash).ToLowerInvariant(), Convert.ToBase64String(hash)];

        await db.SendOkAsync(HttpMethod.Post, $"{org}/documents", owner, new { documentType = "OTHER", originalFileName = "a.pdf", contentType = "application/pdf", fileSize = 10 }, 201);
        await db.SendOkAsync(HttpMethod.Post, $"{org}/addresses", owner, new { addressType = "OFFICE", addressLine1 = "1 Street", city = "Hanoi", countryCode = "VN" }, 201);
        var accepted = await (await db.SendAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, new { token })).Content.ReadAsStringAsync();

        var bodies = new List<string> { createBody, accepted };
        foreach (var path in new[] { org, "/api/organizations", $"{org}/roles", $"{org}/members", $"{org}/invitations", $"{org}/documents", $"{org}/addresses" })
        {
            bodies.Add(await (await db.SendAsync(HttpMethod.Get, path, owner)).Content.ReadAsStringAsync());
        }

        string[] forbiddenFields = ["tokenHash", "rowVersion", "fileStorageKey", "password", "createdByUserId", "domainEvents", "normalizedEmail"];
        foreach (var body in bodies)
        {
            Assert.All(hashForms, h => Assert.DoesNotContain(h, body, StringComparison.Ordinal));
            Assert.All(forbiddenFields, f => Assert.DoesNotContain($"\"{f}\"", body, StringComparison.OrdinalIgnoreCase));
        }

        // The token appears only in the creation response.
        Assert.Single(bodies, b => b.Contains(token, StringComparison.Ordinal));
        Assert.DoesNotContain(db.Factory.Logs.Entries, e => e.Message.Contains(token, StringComparison.Ordinal) || hashForms.Any(h => e.Message.Contains(h, StringComparison.Ordinal)));
    }

    private Task<List<string>> ActiveOwnerCountAsync(Guid organizationId) =>
        db.QueryAsync("""
            SELECT COUNT(*) FROM [organizations].[OrganizationMemberRoles] mr
            JOIN [organizations].[OrganizationRoles] r ON r.Id = mr.OrganizationRoleId
            JOIN [organizations].[OrganizationMembers] m ON m.Id = mr.OrganizationMemberId
            WHERE r.OrganizationId = @o AND r.Code = 'OWNER' AND m.Status = 'ACTIVE'
            """, ("@o", organizationId));
}
