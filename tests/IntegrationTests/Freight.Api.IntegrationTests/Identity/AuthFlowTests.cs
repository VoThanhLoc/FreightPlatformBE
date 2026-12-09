using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;
using Identity.Domain.Sessions;
using Identity.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>End-to-end Identity flows against a real, migrated SQL Server database (opt-in).</summary>
public sealed class AuthFlowTests(IdentityDatabaseFixture db) : IClassFixture<IdentityDatabaseFixture>
{
    public const string Password = "Integration-pass-1";

    private static string Str(JsonElement json, string property) => json.GetProperty(property).GetString()!;

    [SqlServerFact]
    public async Task Migration_creates_only_identity_objects_and_reference_data()
    {
        await using var connection = new SqlConnection(db.ConnectionString);
        await connection.OpenAsync();

        async Task<List<string>> QueryAsync(string sql)
        {
            await using var command = new SqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();
            var rows = new List<string>();
            while (await reader.ReadAsync())
            {
                rows.Add(reader.GetString(0));
            }

            return rows;
        }

        var tables = await QueryAsync("SELECT s.name + '.' + t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id ORDER BY 1");
        Assert.Equal(
            ["identity.__EFMigrationsHistory", "identity.Permissions", "identity.RefreshTokens", "identity.RolePermissions", "identity.Roles", "identity.UserProfiles", "identity.UserRoles", "identity.Users", "identity.UserSessions"],
            tables);
        Assert.Contains(await QueryAsync("SELECT MigrationId FROM [identity].[__EFMigrationsHistory]"), m => m.EndsWith("_InitialIdentity", StringComparison.Ordinal));
        Assert.Equal(["PLATFORM_ADMIN"], await QueryAsync("SELECT Code FROM [identity].[Roles]"));
        Assert.Equal(["IDENTITY.USER.READ"], await QueryAsync("SELECT p.Code FROM [identity].[RolePermissions] rp JOIN [identity].[Permissions] p ON p.Id = rp.PermissionId"));
        Assert.Equal(
            ["IX_Users_NormalizedEmail:([NormalizedEmail] IS NOT NULL)", "IX_Users_NormalizedPhoneNumber:([NormalizedPhoneNumber] IS NOT NULL)"],
            await QueryAsync("SELECT name + ':' + filter_definition FROM sys.indexes WHERE object_id = OBJECT_ID('identity.Users') AND is_unique = 1 AND has_filter = 1 ORDER BY name"));

        await db.WithContextAsync(async context => Assert.Empty(await context.Database.GetPendingMigrationsAsync()));
    }

    [SqlServerFact]
    public async Task Register_login_me_and_refresh_rotation_with_reuse_detection()
    {
        var email = IdentityDatabaseFixture.NewEmail();

        var register = await db.RegisterAsync(email.ToUpperInvariant());
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var registerBody = await register.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hash", registerBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Password, registerBody, StringComparison.Ordinal);

        var duplicate = await ProblemResponse.ReadAsync(await db.RegisterAsync(email));
        duplicate.AssertStandardShape(409, "/api/auth/register");
        Assert.Equal("Auth.IdentifierAlreadyRegistered", duplicate.String("errorCode"));

        var login = await (await db.LoginAsync(email)).Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = Str(login, "refreshToken");
        var accessToken = Str(login, "accessToken");
        Assert.Equal("Bearer", Str(login, "tokenType"));
        Assert.Empty(login.GetProperty("user").GetProperty("roles").EnumerateArray());

        // Only the SHA-256 of the refresh token and a BCrypt hash of the password are stored.
        await db.WithContextAsync(async context =>
        {
            var user = await context.Users.SingleAsync(u => u.NormalizedEmail == email);
            Assert.StartsWith("$2", user.PasswordHash, StringComparison.Ordinal);
            var stored = await context.RefreshTokens.SingleAsync(t => t.UserId == user.Id);
            Assert.Equal(SHA256.HashData(Encoding.ASCII.GetBytes(refreshToken)), stored.TokenHash);
            Assert.False(user.EmailVerified);
            Assert.Empty(await context.UserRoles.Where(r => r.UserId == user.Id).ToListAsync());
        });

        var me = await db.SendAsync(HttpMethod.Get, "/api/auth/me", accessToken);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var meBody = await me.Content.ReadAsStringAsync();
        Assert.Contains(email.ToUpperInvariant(), meBody, StringComparison.Ordinal); // displayed as entered; look-up uses the normalized form
        Assert.DoesNotContain("hash", meBody, StringComparison.OrdinalIgnoreCase);

        var rotated = await db.RefreshAsync(refreshToken);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var rotatedBody = await rotated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(refreshToken, Str(rotatedBody, "refreshToken"));
        Assert.Equal(Str(login, "sessionId"), Str(rotatedBody, "sessionId"));

        // Presenting the old token again right away (client retry) is rejected without harming the session.
        var retry = await ProblemResponse.ReadAsync(await db.RefreshAsync(refreshToken));
        retry.AssertStandardShape(409, "/api/auth/refresh-token");
        Assert.Equal("Auth.RefreshTokenAlreadyRotated", retry.String("errorCode"));
        Assert.Equal(HttpStatusCode.OK, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(rotatedBody, "accessToken"))).StatusCode);

        // Genuine reuse: the old token is replayed after the grace period. Simulate the elapsed time by moving the
        // rotation 1 minute into the past.
        await BackdateRotationAsync(refreshToken);
        var reuse = await ProblemResponse.ReadAsync(await db.RefreshAsync(refreshToken));
        reuse.AssertStandardShape(401, "/api/auth/refresh-token");
        Assert.Equal("Auth.InvalidRefreshToken", reuse.String("errorCode"));

        // The whole family is revoked: the newest refresh token and the session's access tokens stop working.
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.RefreshAsync(Str(rotatedBody, "refreshToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(rotatedBody, "accessToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", accessToken)).StatusCode);

        await db.WithContextAsync(async context =>
        {
            var session = await context.UserSessions.SingleAsync(s => s.Id == Guid.Parse(Str(login, "sessionId")));
            Assert.Equal(RevocationReason.ReuseDetected, session.RevocationReason);
            Assert.Equal(0, await context.RefreshTokens.CountAsync(t => t.UserSessionId == session.Id && t.RevokedAt == null));
        });
    }

    [SqlServerFact]
    public async Task Concurrent_refreshes_with_the_same_token_have_one_winner_whose_tokens_stay_valid()
    {
        var login = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());
        var refreshToken = Str(login, "refreshToken");
        var sessionId = Guid.Parse(Str(login, "sessionId"));

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => db.RefreshAsync(refreshToken)));

        // 1. Exactly one refresh succeeds; every other request is a conflict, not a reuse.
        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        foreach (var loser in responses.Where(r => r != winner))
        {
            var problem = await ProblemResponse.ReadAsync(loser);
            problem.AssertStandardShape(409, "/api/auth/refresh-token");
            Assert.Equal("Auth.RefreshTokenAlreadyRotated", problem.String("errorCode"));
        }

        // 2. Exactly one successor was issued and the session is still active.
        await db.WithContextAsync(async context =>
        {
            Assert.Equal(2, await context.RefreshTokens.CountAsync(t => t.UserSessionId == sessionId));
            Assert.Null((await context.UserSessions.SingleAsync(s => s.Id == sessionId)).RevokedAt);
        });

        // 3. The winner's tokens work: its access token is accepted and its refresh token rotates again.
        var winnerBody = await winner.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(winnerBody, "accessToken"))).StatusCode);
        var next = await db.RefreshAsync(Str(winnerBody, "refreshToken"));
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        var nextBody = await next.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.OK, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(nextBody, "accessToken"))).StatusCode);
    }

    [SqlServerFact]
    public async Task Repeated_concurrent_refresh_races_never_produce_two_successes_or_a_revoked_session()
    {
        for (var round = 0; round < 5; round++)
        {
            var login = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());
            var token = Str(login, "refreshToken");

            var responses = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => db.RefreshAsync(token)));

            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            var winner = await responses.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(HttpStatusCode.OK, (await db.RefreshAsync(Str(winner, "refreshToken"))).StatusCode);
        }
    }

    [SqlServerFact]
    public async Task Logout_racing_a_refresh_always_ends_the_session()
    {
        for (var round = 0; round < 5; round++)
        {
            var login = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());
            var token = Str(login, "refreshToken");
            var client = db.Factory.CreateClient();

            var refreshTask = db.RefreshAsync(token);
            var logoutTask = client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = token });
            await Task.WhenAll(refreshTask, logoutTask);

            Assert.Equal(HttpStatusCode.NoContent, logoutTask.Result.StatusCode);
            await db.WithContextAsync(async context =>
                Assert.Equal(RevocationReason.Logout, (await context.UserSessions.SingleAsync(s => s.Id == Guid.Parse(Str(login, "sessionId")))).RevocationReason));

            // Whatever the refresh returned, nothing issued for this session is usable after logout.
            if (refreshTask.Result.StatusCode == HttpStatusCode.OK)
            {
                var refreshed = await refreshTask.Result.Content.ReadFromJsonAsync<JsonElement>();
                Assert.Equal(HttpStatusCode.Unauthorized, (await db.RefreshAsync(Str(refreshed, "refreshToken"))).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(refreshed, "accessToken"))).StatusCode);
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(login, "accessToken"))).StatusCode);
        }
    }

    private Task BackdateRotationAsync(string refreshToken) =>
        db.ExecuteSqlAsync(
            "UPDATE [identity].[RefreshTokens] SET RevokedAt = DATEADD(MINUTE, -1, RevokedAt) WHERE TokenHash = @hash",
            ("@hash", SHA256.HashData(Encoding.ASCII.GetBytes(refreshToken))));

    [SqlServerFact]
    public async Task Logout_is_idempotent_and_ends_the_session_immediately()
    {
        var login = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());
        var client = db.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = Str(login, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = Str(login, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = "unknown" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(login, "accessToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.RefreshAsync(Str(login, "refreshToken"))).StatusCode);
    }

    [SqlServerFact]
    public async Task Logout_all_revokes_every_session_and_keeps_them_for_audit()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        var first = await db.RegisterAndLoginAsync(email);
        var second = await (await db.LoginAsync(email)).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.NoContent, (await db.SendAsync(HttpMethod.Post, "/api/auth/logout-all", Str(first, "accessToken"))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(second, "accessToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.RefreshAsync(Str(second, "refreshToken"))).StatusCode);
        await db.WithContextAsync(async context =>
        {
            var userId = Guid.Parse(first.GetProperty("user").GetProperty("id").GetString()!);
            var sessions = await context.UserSessions.Where(s => s.UserId == userId).ToListAsync();
            Assert.Equal(2, sessions.Count);
            Assert.All(sessions, s => Assert.Equal(RevocationReason.LogoutAll, s.RevocationReason));
        });
    }

    [SqlServerFact]
    public async Task Change_password_requires_the_current_password_and_signs_out_everywhere()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        var login = await db.RegisterAndLoginAsync(email);
        const string newPassword = "Changed-pass-22";

        var wrong = await ProblemResponse.ReadAsync(await db.SendAsync(HttpMethod.Post, "/api/auth/change-password", Str(login, "accessToken"), new { currentPassword = "Wrong-pass-1", newPassword, confirmNewPassword = newPassword }));
        wrong.AssertStandardShape(400, "/api/auth/change-password");
        Assert.Equal("Auth.InvalidCurrentPassword", wrong.String("errorCode"));

        var changed = await db.SendAsync(HttpMethod.Post, "/api/auth/change-password", Str(login, "accessToken"), new { currentPassword = Password, newPassword, confirmNewPassword = newPassword });
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(login, "accessToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.LoginAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await db.LoginAsync(email, newPassword)).StatusCode);
    }

    [SqlServerFact]
    public async Task Repeated_failures_lock_the_account_with_the_same_generic_response()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        Assert.Equal(HttpStatusCode.Created, (await db.RegisterAsync(email)).StatusCode);
        var unknown = await ProblemResponse.ReadAsync(await db.LoginAsync(IdentityDatabaseFixture.NewEmail()));

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await db.LoginAsync(email, "Wrong-pass-1")).StatusCode);
        }

        var locked = await ProblemResponse.ReadAsync(await db.LoginAsync(email));
        locked.AssertStandardShape(401, "/api/auth/login");
        Assert.Equal(unknown.String("errorCode"), locked.String("errorCode"));
        Assert.Equal(unknown.String("detail"), locked.String("detail"));
    }

    [SqlServerFact]
    public async Task Permission_protected_endpoint_allows_platform_admins_only()
    {
        var adminEmail = IdentityDatabaseFixture.NewEmail();
        var admin = await db.RegisterAndLoginAsync(adminEmail);
        var member = await db.RegisterAndLoginAsync(IdentityDatabaseFixture.NewEmail());
        var memberId = member.GetProperty("user").GetProperty("id").GetString()!;

        var forbidden = await ProblemResponse.ReadAsync(await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{memberId}", Str(member, "accessToken")));
        forbidden.AssertStandardShape(403, $"/api/identity/users/{memberId}");
        Assert.Equal(HttpStatusCode.Forbidden, (await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{memberId}", Str(admin, "accessToken"))).StatusCode);

        // Granting PLATFORM_ADMIN is an explicit administrative act (no API or registration path grants it).
        await db.WithContextAsync(async context =>
        {
            var user = await context.Users.Include(u => u.Roles).SingleAsync(u => u.NormalizedEmail == adminEmail);
            user.AssignRole(IdentitySeedData.PlatformAdminRoleId, null, DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        });

        var adminLogin = await (await db.LoginAsync(adminEmail)).Content.ReadFromJsonAsync<JsonElement>();
        var token = new JsonWebToken(Str(adminLogin, "accessToken"));
        Assert.Equal(["PLATFORM_ADMIN"], token.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal(["IDENTITY.USER.READ"], adminLogin.GetProperty("user").GetProperty("permissions").EnumerateArray().Select(p => p.GetString()));

        var allowed = await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{memberId}", Str(adminLogin, "accessToken"));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await db.SendAsync(HttpMethod.Get, $"/api/identity/users/{Guid.NewGuid()}", Str(adminLogin, "accessToken"))).StatusCode);
    }

    [SqlServerFact]
    public async Task Suspension_takes_effect_immediately_on_existing_tokens()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        var login = await db.RegisterAndLoginAsync(email);

        await db.WithContextAsync(async context =>
        {
            var user = await context.Users.SingleAsync(u => u.NormalizedEmail == email);
            user.Suspend(DateTimeOffset.UtcNow);
            await context.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await db.SendAsync(HttpMethod.Get, "/api/auth/me", Str(login, "accessToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await db.RefreshAsync(Str(login, "refreshToken"))).StatusCode);
        var suspended = await ProblemResponse.ReadAsync(await db.LoginAsync(email));
        suspended.AssertStandardShape(403, "/api/auth/login");
        Assert.Equal("Auth.AccountSuspended", suspended.String("errorCode"));
    }
}
