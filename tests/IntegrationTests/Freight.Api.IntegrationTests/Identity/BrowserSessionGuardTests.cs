using System.Net;
using System.Net.Http.Json;
using Freight.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using static Freight.Api.IntegrationTests.Identity.BrowserSessionHttp;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>
/// The CSRF/origin guard and the cookie transport, as far as they work without a database: the guard runs before model
/// binding and the use case, and an absent cookie is rejected by the use case before any query.
/// </summary>
public sealed class BrowserSessionGuardTests(ProductionBrowserApiFactory factory) : IClassFixture<ProductionBrowserApiFactory>
{
    public static TheoryData<string> CookieEndpoints => new() { "/api/auth/login", "/api/auth/refresh-token", "/api/auth/logout" };

    private HttpClient Client() => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private async Task<ProblemResponse> RefusedAsync(HttpRequestMessage request, int status, string errorCode)
    {
        var path = request.RequestUri!.OriginalString;
        var response = await Client().SendAsync(request);
        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(status, path);
        Assert.Equal(errorCode, problem.String("errorCode"));
        Assert.False(HasAnySetCookie(response), "a refused request must not set or delete the cookie");
        return problem;
    }

    [Fact]
    public async Task Allowed_origin_passes_the_guard_and_reaches_the_use_case()
    {
        // Login reaches model validation (400 for the empty body), not the guard's 403.
        var login = await ProblemResponse.ReadAsync(await Client().SendAsync(Post("/api/auth/login")));
        login.AssertStandardShape(400, "/api/auth/login");
        Assert.True(login.Has("errors"));

        // A charset parameter is still JSON.
        var withCharset = await Client().SendAsync(Post("/api/auth/login", contentType: "application/json; charset=utf-8"));
        Assert.Equal(HttpStatusCode.BadRequest, withCharset.StatusCode);
    }

    [Fact]
    public async Task Browser_refresh_without_a_cookie_is_401_and_clears_the_cookie_with_production_attributes()
    {
        var response = await Client().SendAsync(Post("/api/auth/refresh-token"));

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(401, "/api/auth/refresh-token");
        Assert.Equal("Auth.InvalidRefreshToken", problem.String("errorCode"));
        AssertCleared(response);
        AssertNoStore(response);
    }

    [Theory]
    [InlineData("not-a-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Browser_refresh_with_a_malformed_cookie_is_401_and_clears_it(string cookie)
    {
        var response = await Client().SendAsync(Post("/api/auth/refresh-token", cookie: cookie));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertCleared(response);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-token")]
    public async Task Browser_logout_with_a_missing_or_invalid_cookie_is_204_and_clears_it(string? cookie)
    {
        var response = await Client().SendAsync(Post("/api/auth/logout", cookie: cookie));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        AssertCleared(response);
        AssertNoStore(response);
    }

    [Theory]
    [InlineData("https://evil.test")]
    [InlineData("https://app.freight.test.evil.test")]
    [InlineData("https://evil.app.freight.test")]
    [InlineData("http://app.freight.test")]
    [InlineData("https://app.freight.test:8443")]
    [InlineData("https://APP.freight.test")]
    [InlineData("https://app.freight.test/")]
    [InlineData("null")]
    public async Task Untrusted_origin_is_refused_on_every_cookie_endpoint(string origin)
    {
        foreach (var path in new[] { "/api/auth/login", "/api/auth/refresh-token", "/api/auth/logout" })
        {
            await RefusedAsync(Post(path, json: "{\"identifier\":\"a@b.test\",\"password\":\"x\"}", cookie: "victim-cookie", origin: origin),
                403, "Auth.BrowserOriginNotAllowed");
        }
    }

    [Theory]
    [MemberData(nameof(CookieEndpoints))]
    public async Task Missing_origin_is_refused(string path) =>
        await RefusedAsync(Post(path, cookie: "victim-cookie", origin: null), 403, "Auth.BrowserOriginNotAllowed");

    [Fact]
    public async Task Repeated_origin_headers_are_refused()
    {
        var request = Post("/api/auth/refresh-token");
        request.Headers.TryAddWithoutValidation("Origin", "https://evil.test");
        await RefusedAsync(request, 403, "Auth.BrowserOriginNotAllowed");
    }

    [Theory]
    [InlineData("cross-site")]
    [InlineData("same-site")]
    [InlineData("none")]
    public async Task Fetch_metadata_other_than_same_origin_is_refused_even_with_an_allowed_origin(string fetchSite) =>
        await RefusedAsync(Post("/api/auth/refresh-token", cookie: "victim-cookie", fetchSite: fetchSite), 403, "Auth.BrowserOriginNotAllowed");

    [Fact]
    public async Task Missing_fetch_metadata_is_accepted_for_browsers_that_do_not_send_it()
    {
        var response = await Client().SendAsync(Post("/api/auth/refresh-token", fetchSite: null));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); // passed the guard; no cookie
    }

    [Theory]
    [InlineData("Browser")]
    [InlineData("BROWSER")]
    [InlineData("native")]
    [InlineData("browser, browser")]
    [InlineData("1")]
    public async Task Incorrect_client_marker_is_a_validation_problem(string marker)
    {
        foreach (var path in new[] { "/api/auth/login", "/api/auth/refresh-token", "/api/auth/logout" })
        {
            await RefusedAsync(Post(path, marker: marker), 400, "Auth.ClientModeInvalid");
        }
    }

    [Fact]
    public async Task Repeated_client_marker_headers_are_a_validation_problem()
    {
        var request = Post("/api/auth/logout");
        request.Headers.TryAddWithoutValidation("X-FP-Client", "browser");
        await RefusedAsync(request, 400, "Auth.ClientModeInvalid");
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data; boundary=x")]
    [InlineData("application/xml")]
    [InlineData("application/json-patch+json")]
    public async Task Content_types_other_than_json_are_refused_in_browser_mode(string contentType)
    {
        foreach (var path in new[] { "/api/auth/login", "/api/auth/refresh-token", "/api/auth/logout" })
        {
            await RefusedAsync(Post(path, json: "{}", cookie: "victim-cookie", contentType: contentType), 415, "Auth.BrowserContentTypeInvalid");
        }
    }

    [Fact]
    public async Task Browser_mode_rejects_a_refresh_token_in_the_body()
    {
        foreach (var path in new[] { "/api/auth/refresh-token", "/api/auth/logout" })
        {
            await RefusedAsync(Post(path, json: "{\"refreshToken\":\"abc\"}"), 400, "Auth.RefreshTokenNotAllowedInBody");
        }
    }

    [Fact]
    public async Task Without_the_marker_the_cookie_is_never_read_or_written()
    {
        // A cross-site form or fetch cannot add the marker, so it is a native request: the cookie the browser attached is
        // ignored, the body token is required and no cookie is set or deleted.
        foreach (var path in new[] { "/api/auth/refresh-token", "/api/auth/logout" })
        {
            var response = await Client().SendAsync(Post(path, cookie: "victim-cookie", origin: "https://evil.test", marker: null, fetchSite: "cross-site"));
            var problem = await ProblemResponse.ReadAsync(response);
            problem.AssertStandardShape(400, path);
            Assert.True(problem.Has("errors"));
            Assert.False(HasAnySetCookie(response));
        }

        // A cross-site HTML form (urlencoded, no marker) does not even bind.
        var form = await Client().SendAsync(Post("/api/auth/login", json: "identifier=a&password=b", origin: "https://evil.test",
            marker: null, contentType: "application/x-www-form-urlencoded", fetchSite: "cross-site"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, form.StatusCode);
        Assert.False(HasAnySetCookie(form));
    }

    [Fact]
    public async Task Native_requests_are_not_subject_to_the_origin_policy()
    {
        var response = await Client().PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken = "not-a-token" });

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(401, "/api/auth/refresh-token");
        Assert.Equal("Auth.InvalidRefreshToken", problem.String("errorCode"));
        Assert.False(HasAnySetCookie(response), "native mode never touches the cookie");

        // The native 400 for a missing body token is unchanged.
        var missing = await ProblemResponse.ReadAsync(await Client().PostAsJsonAsync("/api/auth/logout", new { }));
        missing.AssertStandardShape(400, "/api/auth/logout");
        Assert.True(missing.Json.GetProperty("errors").TryGetProperty("RefreshToken", out _));
    }

    [Fact]
    public async Task Logout_all_still_requires_the_bearer_token_before_any_browser_handling()
    {
        foreach (var origin in new[] { BrowserApiFactory.AppOrigin, "https://evil.test" })
        {
            var response = await Client().SendAsync(Post("/api/auth/logout-all", cookie: "victim-cookie", origin: origin));

            // Authorization runs before the guard: no access token, 401, and the cookie is neither read nor deleted.
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.False(HasAnySetCookie(response));
        }
    }

    [Fact]
    public async Task Refused_requests_never_log_cookie_values()
    {
        const string secret = "CookieValueThatMustNeverBeLogged_0123456789abcdefghijklmnopqrstu";
        await Client().SendAsync(Post("/api/auth/refresh-token", cookie: secret, origin: "https://evil.test"));
        await Client().SendAsync(Post("/api/auth/logout", cookie: secret, origin: null));
        await Client().SendAsync(Post("/api/auth/refresh-token", cookie: secret));

        Assert.Contains(factory.Logs.Entries, e => e.Message.Contains("Browser-mode authentication request", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(secret, StringComparison.Ordinal));
    }
}

public sealed class RateLimitedBrowserApiFactory() : BrowserApiFactory("Production", UnreachableDatabase)
{
    protected override int RateLimitPermits => 3;
}

public sealed class BrowserSessionRateLimitingTests(RateLimitedBrowserApiFactory factory) : IClassFixture<RateLimitedBrowserApiFactory>
{
    [Fact]
    public async Task Browser_mode_requests_share_the_existing_auth_rate_limit_including_refused_ones()
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(Post("/api/auth/refresh-token"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(Post("/api/auth/login", origin: "https://evil.test"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(Post("/api/auth/logout"))).StatusCode);

        var limited = await ProblemResponse.ReadAsync(await client.SendAsync(Post("/api/auth/refresh-token")));
        limited.AssertStandardShape(429, "/api/auth/refresh-token");
    }
}
