using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Freight.Api.IntegrationTests.Support;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>
/// Authentication behaviour that needs no database: token validation fails before the session check, and request
/// validation and rate limiting run before any use case.
/// </summary>
public sealed class AuthEndpointTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    private async Task<HttpResponseMessage> GetMeAsync(string? bearer)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await factory.CreateClient().SendAsync(request);
    }

    [Theory]
    [InlineData("/api/auth/me", "GET")]
    [InlineData("/api/auth/logout-all", "POST")]
    [InlineData("/api/auth/change-password", "POST")]
    [InlineData("/api/identity/users/0193a8c0-0000-7000-8000-000000000001", "GET")]
    public async Task Protected_endpoints_require_authentication(string path, string method)
    {
        var response = await factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method == "POST" ? JsonContent.Create(new { }) : null,
        });

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(401, path);
        Assert.Contains("Bearer", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Malformed_token_is_rejected() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync("not.a.jwt")).StatusCode);

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var otherKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(AccessTokenFactory.Create(otherKey))).StatusCode);
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        var expired = AccessTokenFactory.Create(factory.SigningKey, expires: DateTimeOffset.UtcNow.AddMinutes(-5));

        var response = await GetMeAsync(expired);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.DoesNotContain("expired", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("SomeoneElse", "FreightPlatform.Clients")]
    [InlineData("FreightPlatform", "AnotherAudience")]
    public async Task Token_with_wrong_issuer_or_audience_is_rejected(string issuer, string audience) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(AccessTokenFactory.Create(factory.SigningKey, issuer: issuer, audience: audience))).StatusCode);

    [Fact]
    public async Task Unsigned_token_is_rejected()
    {
        var unsigned = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler().CreateToken(
            """{"sub":"00000000-0000-0000-0000-000000000001","sid":"00000000-0000-0000-0000-000000000002","iss":"FreightPlatform","aud":"FreightPlatform.Clients","exp":4102444800}""");

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(unsigned)).StatusCode);
    }

    [Fact]
    public async Task Register_with_missing_fields_is_a_validation_problem()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = "a@example.com" });

        var problem = await ProblemResponse.ReadAsync(response);
        problem.AssertStandardShape(400, "/api/auth/register");
        Assert.True(problem.Has("errors"));
    }

    [Fact]
    public async Task Anonymous_endpoints_are_reachable_without_a_token()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { identifier = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public sealed class RateLimitedApiFactory() : FreightApiFactory("Production", UnreachableDatabase)
{
    protected override int RateLimitPermits => 3;
}

public sealed class AuthRateLimitingTests(RateLimitedApiFactory factory) : IClassFixture<RateLimitedApiFactory>
{
    [Fact]
    public async Task Authentication_endpoints_are_rate_limited_with_a_problem_response()
    {
        var client = factory.CreateClient();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/login", new { })).StatusCode);
        }

        var limited = await client.PostAsJsonAsync("/api/auth/login", new { });

        var problem = await ProblemResponse.ReadAsync(limited);
        problem.AssertStandardShape(429, "/api/auth/login");
        Assert.True(limited.Headers.RetryAfter is not null || limited.Headers.Contains("Retry-After"));

        // Liveness is not rate limited.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }
}
