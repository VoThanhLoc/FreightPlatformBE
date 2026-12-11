using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Freight.Api.IntegrationTests.SqlServer;
using Identity.Domain.Sessions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using static Freight.Api.IntegrationTests.Identity.BrowserSessionHttp;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>Browser cookie transport end to end, against a real migrated SQL Server database (opt-in).</summary>
public sealed class BrowserSessionFlowTests(BrowserSessionDatabaseFixture db) : IClassFixture<BrowserSessionDatabaseFixture>
{
    private const string Password = AuthFlowTests.Password;

    private HttpClient Client() => db.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    private async Task<string> RegisterAsync()
    {
        var email = IdentityDatabaseFixture.NewEmail();
        var register = await Client().PostAsJsonAsync("/api/auth/register", new { email, password = Password, confirmPassword = Password, fullName = "Browser User" });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        return email;
    }

    private sealed record BrowserLogin(string Cookie, JsonElement Body, string Raw, Guid SessionId);

    private async Task<BrowserLogin> BrowserLoginAsync(string email)
    {
        var response = await Client().SendAsync(Post("/api/auth/login", Login(email, Password)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement.Clone();
        return new BrowserLogin(IssuedCookie(response).Value.Value!, body, raw, Guid.Parse(body.GetProperty("sessionId").GetString()!));
    }

    private Task<HttpResponseMessage> MeAsync(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = Bearer(accessToken);
        return Client().SendAsync(request);
    }

    private static string AccessToken(JsonElement body) => body.GetProperty("accessToken").GetString()!;

    [SqlServerFact]
    public async Task Browser_login_sets_the_http_only_cookie_and_keeps_the_refresh_token_out_of_the_body()
    {
        var email = await RegisterAsync();
        var response = await Client().SendAsync(Post("/api/auth/login", Login(email, Password)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = IssuedCookie(response);
        AssertAttributes(cookie, secure: true);
        AssertNoStore(response);

        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.False(body.TryGetProperty("refreshToken", out _), "browser login must not return the refresh token");
        Assert.DoesNotContain(cookie.Value.Value!, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(cookie.Value.Value!, string.Join('\n', response.Headers.Where(h => h.Key != "Set-Cookie").SelectMany(h => h.Value)), StringComparison.Ordinal);
        Assert.Equal("Bearer", body.GetProperty("tokenType").GetString());
        Assert.Equal(HttpStatusCode.OK, (await MeAsync(AccessToken(body))).StatusCode);

        // Cookie lifetime follows the refresh token (7-day sliding policy, unchanged), with matching Max-Age.
        var expiresAt = body.GetProperty("refreshTokenExpiresAt").GetDateTimeOffset();
        Assert.Equal(expiresAt.ToUnixTimeSeconds(), cookie.Expires!.Value.ToUnixTimeSeconds());
        Assert.InRange(cookie.MaxAge!.Value, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));
        Assert.InRange(expiresAt - DateTimeOffset.UtcNow, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));

        // The cookie value is an ordinary refresh token: only its SHA-256 hash is stored, exactly as for native clients.
        await db.WithContextAsync(async context =>
        {
            var stored = await context.RefreshTokens.SingleAsync(t => t.TokenHash == Hash(cookie.Value.Value!));
            Assert.Equal(Guid.Parse(body.GetProperty("sessionId").GetString()!), stored.UserSessionId);
        });
    }

    [SqlServerFact]
    public async Task Failed_browser_login_sets_no_cookie()
    {
        var email = await RegisterAsync();
        var response = await Client().SendAsync(Post("/api/auth/login", Login(email, "Wrong-password-1")));

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(401, "/api/auth/login");
        Assert.Equal("Auth.InvalidCredentials", problem.String("errorCode"));
        Assert.False(HasAnySetCookie(response));
    }

    [SqlServerFact]
    public async Task Browser_refresh_reads_the_cookie_rotates_it_and_keeps_the_new_token_out_of_the_body()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());

        var response = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rotated = IssuedCookie(response);
        AssertAttributes(rotated);
        AssertNoStore(response);
        Assert.NotEqual(login.Cookie, rotated.Value.Value);
        var raw = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(raw).RootElement;
        Assert.False(body.TryGetProperty("refreshToken", out _));
        Assert.DoesNotContain(rotated.Value.Value!, raw, StringComparison.Ordinal);
        Assert.Equal(login.SessionId.ToString(), body.GetProperty("sessionId").GetString());
        Assert.Equal(HttpStatusCode.OK, (await MeAsync(AccessToken(body))).StatusCode);

        // Rotation is the existing one: the old token is revoked and its successor is the new cookie.
        await db.WithContextAsync(async context =>
        {
            var old = await context.RefreshTokens.SingleAsync(t => t.TokenHash == Hash(login.Cookie));
            Assert.NotNull(old.RevokedAt);
            Assert.Equal(login.SessionId, (await context.RefreshTokens.SingleAsync(t => t.TokenHash == Hash(rotated.Value.Value!))).UserSessionId);
        });

        // The rotated cookie rotates again.
        Assert.Equal(HttpStatusCode.OK, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: rotated.Value.Value))).StatusCode);
    }

    [SqlServerFact]
    public async Task Already_rotated_cookie_within_the_grace_period_is_409_and_neither_clears_the_cookie_nor_ends_the_session()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());
        var first = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));
        var current = IssuedCookie(first).Value.Value!;

        var retry = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));

        var problem = await ProblemResponse.ReadAsync(retry);
        problem.AssertStandardShape(409, "/api/auth/refresh-token");
        Assert.Equal("Auth.RefreshTokenAlreadyRotated", problem.String("errorCode"));
        Assert.False(HasAnySetCookie(retry), "a 409 must not overwrite or delete the newer cookie");
        Assert.Equal(HttpStatusCode.OK, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: current))).StatusCode);
    }

    [SqlServerFact]
    public async Task Concurrent_browser_refreshes_have_one_winner_and_the_losers_leave_the_cookie_alone()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie))));

        var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        IssuedCookie(winner);
        foreach (var loser in responses.Where(r => r != winner))
        {
            Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
            Assert.False(HasAnySetCookie(loser));
        }

        await db.WithContextAsync(async context =>
        {
            Assert.Equal(2, await context.RefreshTokens.CountAsync(t => t.UserSessionId == login.SessionId));
            Assert.Null((await context.UserSessions.SingleAsync(s => s.Id == login.SessionId)).RevokedAt);
        });
    }

    [SqlServerFact]
    public async Task Reused_cookie_after_the_grace_period_is_401_clears_the_cookie_and_revokes_the_family()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());
        var first = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));
        var current = IssuedCookie(first).Value.Value!;
        await db.ExecuteSqlAsync("UPDATE [identity].[RefreshTokens] SET RevokedAt = DATEADD(MINUTE, -1, RevokedAt) WHERE TokenHash = @hash", ("@hash", Hash(login.Cookie)));

        var reuse = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));

        var problem = await ProblemResponse.ReadAsync(reuse);
        problem.AssertStandardShape(401, "/api/auth/refresh-token");
        Assert.Equal("Auth.InvalidRefreshToken", problem.String("errorCode"));
        AssertCleared(reuse);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: current))).StatusCode);
        await db.WithContextAsync(async context =>
            Assert.Equal(RevocationReason.ReuseDetected, (await context.UserSessions.SingleAsync(s => s.Id == login.SessionId)).RevocationReason));
    }

    [SqlServerFact]
    public async Task Expired_cookie_is_401_and_clears_the_cookie()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());
        await db.ExecuteSqlAsync("UPDATE [identity].[RefreshTokens] SET ExpiresAt = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE TokenHash = @hash", ("@hash", Hash(login.Cookie)));

        var response = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(401, "/api/auth/refresh-token");
        Assert.Equal("Auth.InvalidRefreshToken", problem.String("errorCode"));
        AssertCleared(response);
    }

    [SqlServerFact]
    public async Task Unknown_cookie_is_401_and_clears_the_cookie()
    {
        var unknown = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var response = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: unknown));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertCleared(response);
    }

    [SqlServerFact]
    public async Task Browser_logout_revokes_the_shared_session_and_clears_the_cookie()
    {
        // Portal and Admin share the host, so they share this one cookie and session.
        var login = await BrowserLoginAsync(await RegisterAsync());
        var portalAccess = AccessToken(login.Body);
        var adminRefresh = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));
        var shared = IssuedCookie(adminRefresh).Value.Value!;
        var adminAccess = AccessToken(await adminRefresh.Content.ReadFromJsonAsync<JsonElement>());

        var logout = await Client().SendAsync(Post("/api/auth/logout", cookie: shared));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        AssertCleared(logout);
        AssertNoStore(logout);
        await db.WithContextAsync(async context =>
        {
            var session = await context.UserSessions.SingleAsync(s => s.Id == login.SessionId);
            Assert.Equal(RevocationReason.Logout, session.RevocationReason);
            Assert.Equal(0, await context.RefreshTokens.CountAsync(t => t.UserSessionId == session.Id && t.RevokedAt == null));
        });
        Assert.Equal(HttpStatusCode.Unauthorized, (await MeAsync(portalAccess)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await MeAsync(adminAccess)).StatusCode);
        var refresh = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: shared));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        AssertCleared(refresh);

        // Idempotent: logging out again with the now-revoked cookie is still 204 and still clears it.
        var again = await Client().SendAsync(Post("/api/auth/logout", cookie: shared));
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        AssertCleared(again);
    }

    [SqlServerFact]
    public async Task Login_csrf_from_another_origin_creates_no_session_and_sets_no_cookie()
    {
        var email = await RegisterAsync();

        foreach (var origin in new[] { "https://evil.test", null })
        {
            var response = await Client().SendAsync(Post("/api/auth/login", Login(email, Password), origin: origin, fetchSite: "cross-site"));
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.False(HasAnySetCookie(response));
        }

        await db.WithContextAsync(async context =>
        {
            var user = await context.Users.SingleAsync(u => u.NormalizedEmail == email);
            Assert.Equal(0, await context.UserSessions.CountAsync(s => s.UserId == user.Id));
        });
    }

    [SqlServerFact]
    public async Task Refresh_and_logout_csrf_neither_rotate_nor_revoke_the_session()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());

        foreach (var path in new[] { "/api/auth/refresh-token", "/api/auth/logout" })
        {
            var forged = await Client().SendAsync(Post(path, cookie: login.Cookie, origin: "https://evil.test", fetchSite: "cross-site"));
            Assert.Equal(HttpStatusCode.Forbidden, forged.StatusCode);
            Assert.False(HasAnySetCookie(forged));
        }

        await db.WithContextAsync(async context =>
        {
            Assert.Null((await context.UserSessions.SingleAsync(s => s.Id == login.SessionId)).RevokedAt);
            Assert.Null((await context.RefreshTokens.SingleAsync(t => t.TokenHash == Hash(login.Cookie))).RevokedAt);
        });
        Assert.Equal(HttpStatusCode.OK, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie))).StatusCode);
    }

    [SqlServerFact]
    public async Task Native_mode_keeps_the_body_token_contract_and_never_uses_the_cookie()
    {
        var email = await RegisterAsync();
        var client = Client();

        var login = await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password, deviceName = "Flutter" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.False(HasAnySetCookie(login));
        var tokens = await login.Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = tokens.GetProperty("refreshToken").GetString()!;
        Assert.True(tokens.TryGetProperty("refreshTokenExpiresAt", out _));

        // A cookie on a native request is ignored: the body token is what counts.
        var refreshRequest = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh-token") { Content = JsonContent.Create(new { refreshToken }) };
        refreshRequest.Headers.TryAddWithoutValidation("Cookie", $"{ProductionCookie}=unrelated");
        var refresh = await client.SendAsync(refreshRequest);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.False(HasAnySetCookie(refresh));
        var rotated = (await refresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("refreshToken").GetString()!;
        Assert.NotEqual(refreshToken, rotated);

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = rotated });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.False(HasAnySetCookie(logout));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken = rotated })).StatusCode);
    }

    private async Task<RevocationReason?> RevocationAsync(Guid sessionId)
    {
        RevocationReason? reason = null;
        await db.WithContextAsync(async context => reason = (await context.UserSessions.SingleAsync(s => s.Id == sessionId)).RevocationReason);
        return reason;
    }

    private async Task<HttpResponseMessage> BrowserLoginWithCookieAsync(string email, string? existingCookie, string password = Password) =>
        await Client().SendAsync(Post("/api/auth/login", Login(email, password), cookie: existingCookie));

    [SqlServerFact]
    public async Task Browser_relogin_over_an_existing_cookie_signs_out_the_previous_session()
    {
        var email = await RegisterAsync();
        var first = await BrowserLoginAsync(email);

        var second = await BrowserLoginWithCookieAsync(email, first.Cookie);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var newCookie = IssuedCookie(second).Value.Value!;
        AssertAttributes(IssuedCookie(second));
        var secondBody = await second.Content.ReadFromJsonAsync<JsonElement>();
        var secondSession = Guid.Parse(secondBody.GetProperty("sessionId").GetString()!);
        Assert.NotEqual(first.SessionId, secondSession);

        // The previous session went through the ordinary logout: revoked, no active token, its tokens unusable.
        Assert.Equal(RevocationReason.Logout, await RevocationAsync(first.SessionId));
        await db.WithContextAsync(async context =>
            Assert.Equal(0, await context.RefreshTokens.CountAsync(t => t.UserSessionId == first.SessionId && t.RevokedAt == null)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await MeAsync(AccessToken(first.Body))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: first.Cookie))).StatusCode);

        // The new session is untouched by it.
        Assert.Null(await RevocationAsync(secondSession));
        Assert.Equal(HttpStatusCode.OK, (await MeAsync(AccessToken(secondBody))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: newCookie))).StatusCode);
    }

    [SqlServerFact]
    public async Task Browser_relogin_as_another_user_signs_out_the_session_the_browser_held()
    {
        // A shared computer: user A's cookie is replaced by user B's sign-in, so A's browser session must not linger.
        var userA = await BrowserLoginAsync(await RegisterAsync());
        var userB = await RegisterAsync();

        var response = await BrowserLoginWithCookieAsync(userB, userA.Cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        IssuedCookie(response);
        Assert.Equal(RevocationReason.Logout, await RevocationAsync(userA.SessionId));
    }

    [SqlServerFact]
    public async Task Failed_browser_relogin_keeps_the_existing_session_and_cookie()
    {
        var email = await RegisterAsync();
        var current = await BrowserLoginAsync(email);

        var failed = await BrowserLoginWithCookieAsync(email, current.Cookie, password: "Wrong-password-1");

        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        Assert.False(HasAnySetCookie(failed));
        Assert.Null(await RevocationAsync(current.SessionId));
        Assert.Equal(HttpStatusCode.OK, (await Client().SendAsync(Post("/api/auth/refresh-token", cookie: current.Cookie))).StatusCode);
    }

    [SqlServerFact]
    public async Task Browser_relogin_with_an_unknown_or_malformed_cookie_just_signs_in()
    {
        var email = await RegisterAsync();
        foreach (var stale in new[] { "not-a-token", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_') })
        {
            var response = await BrowserLoginWithCookieAsync(email, stale);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            IssuedCookie(response);
        }
    }

    [SqlServerFact]
    public async Task Native_login_never_revokes_the_session_of_a_cookie_the_browser_attached()
    {
        var email = await RegisterAsync();
        var browser = await BrowserLoginAsync(email);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { identifier = email, password = Password }) };
        request.Headers.TryAddWithoutValidation("Cookie", $"{ProductionCookie}={browser.Cookie}");
        var native = await Client().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, native.StatusCode);
        Assert.False(HasAnySetCookie(native));
        Assert.True((await native.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("refreshToken", out _));
        Assert.Null(await RevocationAsync(browser.SessionId));
    }

    private Task<HttpResponseMessage> LogoutAllAsync(string accessToken, bool browser, string origin = Support.BrowserApiFactory.AppOrigin, string? cookie = null)
    {
        var request = browser
            ? Post("/api/auth/logout-all", cookie: cookie, origin: origin)
            : new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout-all");
        request.Headers.Authorization = Bearer(accessToken);
        return Client().SendAsync(request);
    }

    [SqlServerFact]
    public async Task Browser_logout_all_revokes_every_session_and_clears_the_cookie()
    {
        var email = await RegisterAsync();
        var browser = await BrowserLoginAsync(email);
        var native = await (await Client().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password })).Content.ReadFromJsonAsync<JsonElement>();
        var nativeSession = Guid.Parse(native.GetProperty("sessionId").GetString()!);

        var response = await LogoutAllAsync(AccessToken(browser.Body), browser: true, cookie: browser.Cookie);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertCleared(response);
        AssertNoStore(response);
        Assert.Equal(RevocationReason.LogoutAll, await RevocationAsync(browser.SessionId));
        Assert.Equal(RevocationReason.LogoutAll, await RevocationAsync(nativeSession));
        var refresh = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: browser.Cookie));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client().PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken = native.GetProperty("refreshToken").GetString() })).StatusCode);
    }

    [SqlServerFact]
    public async Task Native_logout_all_is_unchanged_and_never_touches_the_cookie()
    {
        var email = await RegisterAsync();
        var native = await (await Client().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password })).Content.ReadFromJsonAsync<JsonElement>();
        var sessionId = Guid.Parse(native.GetProperty("sessionId").GetString()!);

        var response = await LogoutAllAsync(AccessToken(native), browser: false);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(HasAnySetCookie(response));
        Assert.Equal(RevocationReason.LogoutAll, await RevocationAsync(sessionId));
    }

    [SqlServerFact]
    public async Task Browser_logout_all_from_an_untrusted_origin_is_refused_without_revoking()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());

        var response = await LogoutAllAsync(AccessToken(login.Body), browser: true, origin: "https://evil.test", cookie: login.Cookie);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(HasAnySetCookie(response));
        Assert.Null(await RevocationAsync(login.SessionId));
    }

    [SqlServerFact]
    public async Task Refresh_tokens_and_cookie_values_are_never_logged()
    {
        var login = await BrowserLoginAsync(await RegisterAsync());
        var refreshed = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie));
        var current = IssuedCookie(refreshed).Value.Value!;
        await Client().SendAsync(Post("/api/auth/refresh-token", cookie: login.Cookie, origin: "https://evil.test"));
        await Client().SendAsync(Post("/api/auth/logout", cookie: current));

        Assert.DoesNotContain(db.Factory.Logs.Entries, e => e.Message.Contains(login.Cookie, StringComparison.Ordinal) || e.Message.Contains(current, StringComparison.Ordinal));
    }
}
