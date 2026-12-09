using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;
using Identity.Domain.Roles;
using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>Seeding, role revocation and lockout under concurrency, against a real migrated database (opt-in).</summary>
public sealed class IdentitySecurityTests(IdentityDatabaseFixture db) : IClassFixture<IdentityDatabaseFixture>
{
    private static string Str(JsonElement json, string property) => json.GetProperty(property).GetString()!;

    [SqlServerFact]
    public async Task Platform_admin_role_is_seeded_as_a_system_role_with_the_user_read_permission()
    {
        await db.WithContextAsync(async context =>
        {
            var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Code == SystemRoles.PlatformAdmin);
            Assert.Equal(IdentitySeedData.PlatformAdminRoleId, role.Id);
            Assert.True(role.IsSystemRole);

            var permissionCodes = await (from rp in context.RolePermissions
                                         join p in context.Permissions on rp.PermissionId equals p.Id
                                         where rp.RoleId == role.Id
                                         select p.Code).ToListAsync();
            Assert.Equal([IdentityPermissions.UserRead], permissionCodes);

            // Nothing is assigned by the migration: no seeded administrator.
            Assert.False(await context.UserRoles.AnyAsync(ur => ur.RoleId == role.Id && ur.AssignedByUserId == null && ur.AssignedAt == IdentitySeedData.SeededAt));
        });
    }

    [SqlServerFact]
    public async Task Documented_first_admin_sql_grants_the_permission_and_is_idempotent()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        var login = await db.RegisterAndLoginAsync(email);
        var otherId = Str((await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail())).GetProperty("user"), "id");
        const string grantSql = """
            INSERT INTO [identity].[UserRoles] (UserId, RoleId, AssignedAt, AssignedByUserId)
            SELECT u.Id, r.Id, SYSDATETIMEOFFSET(), NULL
            FROM [identity].[Users] u CROSS JOIN [identity].[Roles] r
            WHERE u.NormalizedEmail = @email AND r.Code = 'PLATFORM_ADMIN'
              AND NOT EXISTS (SELECT 1 FROM [identity].[UserRoles] x WHERE x.UserId = u.Id AND x.RoleId = r.Id);
            """;

        await db.ExecuteSqlAsync(grantSql, ("@email", email));
        await db.ExecuteSqlAsync(grantSql, ("@email", email)); // running it twice is harmless

        // Permission checks read the database, so the existing token is authorized at once.
        Assert.Equal(HttpStatusCode.OK, (await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{otherId}", Str(login, "accessToken"))).StatusCode);
        var me = await (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(login, "accessToken"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal([SystemRoles.PlatformAdmin], me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal([IdentityPermissions.UserRead], me.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));
    }

    [SqlServerFact]
    public async Task Removing_a_role_takes_effect_immediately_despite_stale_role_claims_in_the_token()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        await db.RegisterAndLoginAsync(email);
        var memberId = Str((await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail())).GetProperty("user"), "id");
        await GrantPlatformAdminAsync(email);

        var admin = await (await db.LoginAsync(email)).Content.ReadFromJsonAsync<JsonElement>();
        var accessToken = Str(admin, "accessToken");
        Assert.Contains(new JsonWebToken(accessToken).Claims, c => c.Type == "role" && c.Value == SystemRoles.PlatformAdmin);
        Assert.Equal(HttpStatusCode.NoContent, (await db.SendAsync(HttpMethod.Get, "/_test/authorization/platform-admin", accessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{memberId}", accessToken)).StatusCode);

        await db.ExecuteSqlAsync(
            "DELETE ur FROM [identity].[UserRoles] ur JOIN [identity].[Users] u ON u.Id = ur.UserId WHERE u.NormalizedEmail = @email",
            ("@email", email));

        // Same (unexpired) token, still carrying the PLATFORM_ADMIN claim: both role- and permission-based checks deny.
        Assert.Equal(HttpStatusCode.Forbidden, (await db.SendAsync(HttpMethod.Get, "/_test/authorization/platform-admin", accessToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{memberId}", accessToken)).StatusCode);
    }

    [SqlServerFact]
    public async Task Role_endpoint_denies_users_without_the_role()
    {
        var login = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());

        var problem = await ProblemResponse.ReadAsync(await db.SendAsync(HttpMethod.Get, "/_test/authorization/platform-admin", Str(login, "accessToken")));

        problem.AssertStandardShape(403, "/_test/authorization/platform-admin");
    }

    [SqlServerFact]
    public async Task Parallel_wrong_passwords_are_all_counted_and_lock_the_account()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        Assert.Equal(HttpStatusCode.Created, (await db.RegisterAsync(email)).StatusCode);

        var failures = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => db.LoginAsync(email, "Wrong-pass-1")));
        Assert.All(failures, f => Assert.Equal(HttpStatusCode.Unauthorized, f.StatusCode));
        await db.WithContextAsync(async context =>
            Assert.Equal(4, (await context.Users.SingleAsync(u => u.NormalizedEmail == email)).FailedLoginAttempts));

        // The 5th failure (limit 5) locks the account; even the correct password is then refused.
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.LoginAsync(email, "Wrong-pass-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.LoginAsync(email)).StatusCode);
        await db.WithContextAsync(async context =>
            Assert.NotNull((await context.Users.SingleAsync(u => u.NormalizedEmail == email)).LockoutEnd));
    }

    [SqlServerFact]
    public async Task A_burst_of_parallel_wrong_passwords_cannot_bypass_lockout()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        Assert.Equal(HttpStatusCode.Created, (await db.RegisterAsync(email)).StatusCode);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => db.LoginAsync(email, "Wrong-pass-1")));

        Assert.Equal(HttpStatusCode.Unauthorized, (await db.LoginAsync(email)).StatusCode);
        await db.WithContextAsync(async context =>
            Assert.True((await context.Users.SingleAsync(u => u.NormalizedEmail == email)).LockoutEnd > DateTimeOffset.UtcNow));
    }

    private Task GrantPlatformAdminAsync(string email) =>
        db.WithContextAsync(async context =>
        {
            var user = await context.Users.Include(u => u.Roles).SingleAsync(u => u.NormalizedEmail == email);
            user.AssignRole(IdentitySeedData.PlatformAdminRoleId, null, DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        });
}
