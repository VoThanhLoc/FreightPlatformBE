using System.Net;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;

namespace Freight.Api.IntegrationTests.Organizations;

/// <summary>End-to-end Organizations flows over HTTP against a real, migrated SQL Server database (opt-in).</summary>
public sealed class OrganizationsApiTests(OrganizationsDatabaseFixture db) : IClassFixture<OrganizationsDatabaseFixture>
{
    private static string? ErrorCode(JsonElement problem) =>
        problem.TryGetProperty("errorCode", out var code) ? code.GetString() : null;

    private async Task<JsonElement> ProblemAsync(HttpMethod method, string path, TestUser? user, int expectedStatus, object? body = null)
    {
        var response = await db.SendAsync(method, path, user, body);
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(expectedStatus == (int)response.StatusCode, $"{method} {path}: expected {expectedStatus}, got {(int)response.StatusCode}: {content}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(content).RootElement.Clone();
    }

    [SqlServerFact]
    public async Task Organization_endpoints_require_authentication()
    {
        var response = await db.SendAsync(HttpMethod.Get, "/api/organizations", user: null);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Creating_an_organization_makes_the_caller_its_owner()
    {
        var owner = await db.SignUpAsync();
        var code = $"ACME-{Guid.NewGuid():N}"[..16];

        var created = await db.SendOkAsync(HttpMethod.Post, "/api/organizations", owner, new { organizationCode = code.ToLowerInvariant(), organizationName = "Acme Logistics", organizationType = "SHIPPER", email = "Ops@Acme.example" }, 201);

        Assert.Equal(code.ToUpperInvariant(), created.GetProperty("organizationCode").GetString());
        Assert.Equal("ops@acme.example", created.GetProperty("email").GetString());
        Assert.Equal("OWNER", created.GetProperty("membership").GetProperty("roles")[0].GetString());

        var id = created.GetProperty("id").GetGuid();
        var members = await db.SendOkAsync(HttpMethod.Get, $"/api/organizations/{id}/members", owner);
        var owners = members.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(owner.Id, Assert.Single(owners).GetProperty("userId").GetGuid());
        Assert.Equal("Org Test User", owners[0].GetProperty("fullName").GetString());

        var mine = await db.SendOkAsync(HttpMethod.Get, "/api/organizations", owner);
        Assert.Contains(mine.GetProperty("items").EnumerateArray(), o => o.GetProperty("id").GetGuid() == id);

        var duplicate = await ProblemAsync(HttpMethod.Post, "/api/organizations", await db.SignUpAsync(), 409, new { organizationCode = code, organizationName = "Copy", organizationType = "OTHER" });
        Assert.Equal("Organization.CodeAlreadyExists", ErrorCode(duplicate));
    }

    [SqlServerFact]
    public async Task Another_user_cannot_reach_an_organization_by_changing_the_id()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var outsider = await db.SignUpAsync();
        var outsiderOrganization = await db.CreateOrganizationAsync(outsider);

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"/api/organizations/{organizationId}", null),
            (HttpMethod.Put, $"/api/organizations/{organizationId}", new { organizationName = "Hijacked", organizationType = "OTHER" }),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/members", null),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/invitations", null),
            (HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", new { email = outsider.Email, roles = new[] { "ADMIN" } }),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/documents", null),
            (HttpMethod.Get, $"/api/organizations/{organizationId}/addresses", null),
        })
        {
            var problem = await ProblemAsync(method, path, outsider, 404, body);
            Assert.Equal("Organization.NotFound", ErrorCode(problem));
        }

        // The outsider's own organization does not list the other organization's members.
        var members = await db.SendOkAsync(HttpMethod.Get, $"/api/organizations/{outsiderOrganization}/members", outsider);
        Assert.Equal(1, members.GetProperty("totalCount").GetInt32());
    }

    [SqlServerFact]
    public async Task Invitation_flow_creates_membership_with_roles_and_the_token_works_only_once()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var recipient = await db.SignUpAsync();

        var response = await db.SendAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, new { email = recipient.Email.ToUpperInvariant(), roles = new[] { "DRIVER", "DISPATCHER" } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);
        var created = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        var token = created.GetProperty("token").GetString()!;
        Assert.Equal("NOT_SENT", created.GetProperty("delivery").GetString());

        // Only the SHA-256 of the token is stored, and it is never listed or logged.
        Assert.Equal(["1"], await db.QueryAsync("SELECT COUNT(*) FROM [organizations].[OrganizationInvitations] WHERE TokenHash = HASHBYTES('SHA2_256', CONVERT(varchar(100), @t))", ("@t", token)));
        var listed = await db.SendAsync(HttpMethod.Get, $"/api/organizations/{organizationId}/invitations", owner);
        var listedBody = await listed.Content.ReadAsStringAsync();
        Assert.DoesNotContain(token, listedBody, StringComparison.Ordinal);
        Assert.DoesNotContain("tokenHash", listedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(db.Factory.Logs.Entries, e => e.Message.Contains(token, StringComparison.Ordinal));

        // Someone else holding the token cannot use it.
        var intruder = await db.SignUpAsync();
        Assert.Equal("Invitation.RecipientMismatch", ErrorCode(await ProblemAsync(HttpMethod.Post, "/api/organization-invitations/accept", intruder, 403, new { token })));

        var accepted = await db.SendOkAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, new { token });
        Assert.Equal(organizationId, accepted.GetProperty("organizationId").GetGuid());
        Assert.Equal(["DISPATCHER", "DRIVER"], accepted.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!).Order(StringComparer.Ordinal));

        Assert.Equal("Invitation.AlreadyAccepted", ErrorCode(await ProblemAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, 422, new { token })));
        Assert.Equal(["ACCEPTED"], await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationInvitations] WHERE Id = @id", ("@id", created.GetProperty("invitation").GetProperty("id").GetGuid())));

        var mine = await db.SendOkAsync(HttpMethod.Get, "/api/organizations", recipient);
        Assert.Contains(mine.GetProperty("items").EnumerateArray(), o => o.GetProperty("id").GetGuid() == organizationId);
    }

    [SqlServerFact]
    public async Task Duplicate_pending_invitations_are_rejected_and_revoked_tokens_are_dead()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var recipient = await db.SignUpAsync();

        var first = await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, new { email = recipient.Email }, 201);
        Assert.Equal("Invitation.AlreadyPending", ErrorCode(await ProblemAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, 409, new { email = recipient.Email })));

        var invitationId = first.GetProperty("invitation").GetProperty("id").GetGuid();
        var revoked = await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations/{invitationId}/revoke", owner);
        Assert.Equal("REVOKED", revoked.GetProperty("status").GetString());

        Assert.Equal("Invitation.Revoked", ErrorCode(await ProblemAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, 422, new { token = first.GetProperty("token").GetString() })));
        await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, new { email = recipient.Email }, 201);
    }

    [SqlServerFact]
    public async Task Expired_invitations_cannot_be_accepted()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var recipient = await db.SignUpAsync();
        var created = await db.SendOkAsync(HttpMethod.Post, $"/api/organizations/{organizationId}/invitations", owner, new { email = recipient.Email }, 201);
        var invitationId = created.GetProperty("invitation").GetProperty("id").GetGuid();

        await db.ExecuteSqlAsync("UPDATE [organizations].[OrganizationInvitations] SET ExpiresAt = DATEADD(minute, -1, SYSDATETIMEOFFSET()) WHERE Id = @id", ("@id", invitationId));

        Assert.Equal("Invitation.Expired", ErrorCode(await ProblemAsync(HttpMethod.Post, "/api/organization-invitations/accept", recipient, 422, new { token = created.GetProperty("token").GetString() })));
        Assert.Equal(["EXPIRED"], await db.QueryAsync("SELECT Status FROM [organizations].[OrganizationInvitations] WHERE Id = @id", ("@id", invitationId)));
    }

    [SqlServerFact]
    public async Task Authorization_matrix_is_enforced_for_lower_roles()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var (manager, _) = await db.AddMemberAsync(organizationId, owner, "MANAGER");
        var (driver, driverMemberId) = await db.AddMemberAsync(organizationId, owner, "DRIVER");
        var (admin, adminMemberId) = await db.AddMemberAsync(organizationId, owner, "ADMIN");
        var org = $"/api/organizations/{organizationId}";

        // DRIVER: reads the organization and addresses only.
        await db.SendOkAsync(HttpMethod.Get, org, driver);
        await db.SendOkAsync(HttpMethod.Get, $"{org}/addresses", driver);
        await db.SendOkAsync(HttpMethod.Get, $"{org}/members/{driverMemberId}", driver);
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"{org}/members", null),
            (HttpMethod.Get, $"{org}/invitations", null),
            (HttpMethod.Get, $"{org}/documents", null),
            (HttpMethod.Put, org, new { organizationName = "Renamed", organizationType = "OTHER" }),
            (HttpMethod.Put, $"{org}/members/{driverMemberId}/roles/ADMIN", null),
            (HttpMethod.Post, $"{org}/invitations", new { email = "x@example.com" }),
        })
        {
            Assert.Equal("Organization.Forbidden", ErrorCode(await ProblemAsync(method, path, driver, 403, body)));
        }

        // MANAGER: invites below their rank, manages addresses, cannot manage members or documents.
        await db.SendOkAsync(HttpMethod.Post, $"{org}/invitations", manager, new { email = $"d.{Guid.NewGuid():N}@example.com", roles = new[] { "DRIVER" } }, 201);
        Assert.Equal("OrganizationRole.NotGrantable", ErrorCode(await ProblemAsync(HttpMethod.Post, $"{org}/invitations", manager, 403, new { email = "a@example.com", roles = new[] { "ADMIN" } })));
        Assert.Equal("Organization.Forbidden", ErrorCode(await ProblemAsync(HttpMethod.Post, $"{org}/members/{driverMemberId}/suspend", manager, 403)));
        Assert.Equal("Organization.Forbidden", ErrorCode(await ProblemAsync(HttpMethod.Post, $"{org}/documents", manager, 403, new { documentType = "OTHER", originalFileName = "a.pdf", contentType = "application/pdf", fileSize = 10 })));

        // ADMIN: manages lower members, cannot touch peers, cannot grant ADMIN/OWNER or transfer ownership.
        await db.SendOkAsync(HttpMethod.Post, $"{org}/members/{driverMemberId}/suspend", admin);
        await db.SendOkAsync(HttpMethod.Post, $"{org}/members/{driverMemberId}/reactivate", admin);
        Assert.Equal("OrganizationRole.NotGrantable", ErrorCode(await ProblemAsync(HttpMethod.Put, $"{org}/members/{driverMemberId}/roles/ADMIN", admin, 403)));
        Assert.Equal("OrganizationMember.CannotManageSelf", ErrorCode(await ProblemAsync(HttpMethod.Put, $"{org}/members/{adminMemberId}/roles/OWNER", admin, 422)));
        Assert.Equal("Organization.Forbidden", ErrorCode(await ProblemAsync(HttpMethod.Post, $"{org}/ownership-transfer", admin, 403, new { newOwnerMemberId = driverMemberId })));
    }

    [SqlServerFact]
    public async Task Ownership_transfer_keeps_exactly_one_owner_and_the_last_owner_cannot_leave()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var (admin, adminMemberId) = await db.AddMemberAsync(organizationId, owner, "ADMIN");
        var org = $"/api/organizations/{organizationId}";
        var ownerMemberId = (await db.SendOkAsync(HttpMethod.Get, org, owner)).GetProperty("membership").GetProperty("memberId").GetGuid();

        Assert.Equal("OrganizationMember.CannotManageSelf", ErrorCode(await ProblemAsync(HttpMethod.Delete, $"{org}/members/{ownerMemberId}", owner, 422)));

        var newOwner = await db.SendOkAsync(HttpMethod.Post, $"{org}/ownership-transfer", owner, new { newOwnerMemberId = adminMemberId });
        Assert.Contains("OWNER", newOwner.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        var previous = await db.SendOkAsync(HttpMethod.Get, $"{org}/members/{ownerMemberId}", admin);
        Assert.Equal(["ADMIN"], previous.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!));
        Assert.Equal(["1"], await db.QueryAsync("""
            SELECT COUNT(*) FROM [organizations].[OrganizationMemberRoles] mr
            JOIN [organizations].[OrganizationRoles] r ON r.Id = mr.OrganizationRoleId
            JOIN [organizations].[OrganizationMembers] m ON m.Id = mr.OrganizationMemberId
            WHERE r.OrganizationId = @org AND r.Code = 'OWNER' AND m.Status = 'ACTIVE'
            """, ("@org", organizationId)));
        Assert.Contains("OWNERSHIP_TRANSFERRED", await db.QueryAsync("SELECT Action FROM [organizations].[OrganizationAuditLog] WHERE OrganizationId = @org", ("@org", organizationId)));

        // The new owner can now remove the previous owner (ranked below them); the removed membership stays as history.
        await db.SendOkAsync(HttpMethod.Delete, $"{org}/members/{ownerMemberId}", admin);
        Assert.Equal("Organization.NotFound", ErrorCode(await ProblemAsync(HttpMethod.Get, org, owner, 404)));
        var removed = await db.SendOkAsync(HttpMethod.Get, $"{org}/members?status=REMOVED", admin);
        Assert.Equal(ownerMemberId, Assert.Single(removed.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [SqlServerFact]
    public async Task Documents_and_addresses_are_managed_within_the_organization()
    {
        var owner = await db.SignUpAsync();
        var organizationId = await db.CreateOrganizationAsync(owner);
        var org = $"/api/organizations/{organizationId}";

        var document = await db.SendOkAsync(HttpMethod.Post, $"{org}/documents", owner, new { documentType = "BUSINESS_REGISTRATION", originalFileName = "registration.pdf", contentType = "application/pdf", fileSize = 2048 }, 201);
        Assert.Equal("PENDING_UPLOAD", document.GetProperty("status").GetString());
        Assert.False(document.TryGetProperty("fileStorageKey", out _));
        var archived = await db.SendOkAsync(HttpMethod.Post, $"{org}/documents/{document.GetProperty("id").GetGuid()}/archive", owner);
        Assert.Equal("ARCHIVED", archived.GetProperty("status").GetString());

        var address = new { addressType = "REGISTERED", addressLine1 = "1 Le Loi", city = "Ho Chi Minh City", countryCode = "VN", latitude = 10.776889m, longitude = 106.700806m };
        var added = await db.SendOkAsync(HttpMethod.Post, $"{org}/addresses", owner, address, 201);
        Assert.Equal(10.776889m, added.GetProperty("latitude").GetDecimal());
        Assert.Equal("Address.RegisteredAddressExists", ErrorCode(await ProblemAsync(HttpMethod.Post, $"{org}/addresses", owner, 409, address)));
        await db.SendOkAsync(HttpMethod.Post, $"{org}/addresses", owner, address with { addressType = "WAREHOUSE" }, 201);

        var list = await db.SendOkAsync(HttpMethod.Get, $"{org}/addresses?pageSize=1", owner);
        Assert.Equal(2, list.GetProperty("totalCount").GetInt32());
        Assert.Single(list.GetProperty("items").EnumerateArray());

        await db.SendOkAsync(HttpMethod.Delete, $"{org}/addresses/{added.GetProperty("id").GetGuid()}", owner, expectedStatus: 204);
        Assert.Equal(["ADDRESS_ADDED", "ADDRESS_ADDED", "ADDRESS_DELETED", "DOCUMENT_ARCHIVED", "DOCUMENT_REGISTERED", "ORGANIZATION_CREATED"],
            await db.QueryAsync("SELECT Action FROM [organizations].[OrganizationAuditLog] WHERE OrganizationId = @org ORDER BY Action", ("@org", organizationId)));
    }
}
