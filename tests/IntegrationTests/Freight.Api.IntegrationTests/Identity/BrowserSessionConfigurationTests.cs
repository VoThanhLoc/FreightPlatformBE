using System.Net;
using System.Net.Http.Json;
using Freight.Api.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using static Freight.Api.IntegrationTests.Identity.BrowserSessionHttp;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>Environment-specific cookie settings, startup validation of unsafe settings, and forwarded-header trust.</summary>
public sealed class BrowserSessionConfigurationTests
{
    private static HttpClient Client(FreightApiFactory factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    [Fact]
    public async Task Production_defaults_use_the_secure_prefixed_host_only_cookie()
    {
        using var factory = new ProductionBrowserApiFactory();
        var response = await Client(factory).SendAsync(Post("/api/auth/refresh-token"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertCleared(response, ProductionCookie, secure: true);
    }

    [Fact]
    public async Task Production_without_configured_origins_refuses_browser_mode_and_keeps_native_mode()
    {
        using var factory = new ProductionApiFactory();

        var browser = await ProblemResponse.ReadAsync(await Client(factory).SendAsync(Post("/api/auth/refresh-token")));
        browser.AssertStandardShape(403, "/api/auth/refresh-token");
        Assert.Equal("Auth.BrowserOriginNotAllowed", browser.String("errorCode"));

        var native = await Client(factory).PostAsJsonAsync("/api/auth/refresh-token", new { refreshToken = "not-a-token" });
        Assert.Equal(HttpStatusCode.Unauthorized, native.StatusCode);
    }

    [Fact]
    public async Task Development_uses_a_non_secure_unprefixed_cookie_for_the_local_http_dev_servers()
    {
        using var factory = new DevelopmentApiFactory();

        foreach (var origin in new[] { "http://localhost:4200", "http://localhost:4300" })
        {
            var response = await Client(factory).SendAsync(Post("/api/auth/refresh-token", origin: origin, cookieName: DevelopmentCookie));
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            AssertCleared(response, DevelopmentCookie, secure: false);
            Assert.Empty(SetCookies(response, ProductionCookie));
        }

        // Development still enforces the origin allow-list.
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(factory).SendAsync(Post("/api/auth/refresh-token", origin: "http://localhost:5000"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client(factory).SendAsync(Post("/api/auth/refresh-token", origin: BrowserApiFactory.AppOrigin))).StatusCode);
    }

    public static TheoryData<string, string, string> UnsafeSettings => new()
    {
        { "BrowserSession:SecureCookie", "false", "SecureCookie must be true outside the Development environment" },
        { "BrowserSession:SameSite", "None", "SameSite must be Lax or Strict" },
        { "BrowserSession:AllowedOrigins:1", "https://*.freight.test", "AllowedOrigins contains 'https://*.freight.test'" },
        { "BrowserSession:AllowedOrigins:1", "*", "AllowedOrigins contains '*'" },
        { "BrowserSession:AllowedOrigins:1", "http://app.freight.test", "AllowedOrigins contains 'http://app.freight.test'" },
        { "BrowserSession:AllowedOrigins:1", "https://app.freight.test/portal", "AllowedOrigins contains 'https://app.freight.test/portal'" },
        { "BrowserSession:AllowedOrigins:1", "https://App.Freight.test", "AllowedOrigins contains 'https://App.Freight.test'" },
        { "BrowserSession:AllowedOrigins:1", "https://user@app.freight.test", "AllowedOrigins contains 'https://user@app.freight.test'" },
        { "BrowserSession:CookiePath", "/api/organizations", "CookiePath must be an absolute path that contains /api/auth" },
        { "BrowserSession:CookieName", "__Host-Refresh", "requires CookiePath = \"/\"" },
        { "BrowserSession:CookieName", "bad;name", "CookieName must be a non-empty cookie name token" },
        { "ReverseProxy:KnownProxies:0", "not-an-ip", "ReverseProxy:KnownProxies contains an invalid IP address 'not-an-ip'" },
        { "ReverseProxy:KnownNetworks:0", "10.0.0.0/99", "ReverseProxy:KnownNetworks contains an invalid CIDR network '10.0.0.0/99'" },
    };

    [Theory]
    [MemberData(nameof(UnsafeSettings))]
    public void Production_startup_fails_on_unsafe_settings(string key, string value, string expectedMessage)
    {
        using var factory = new BrowserApiFactory("Production", FreightApiFactory.UnreachableDatabase, new Dictionary<string, string?>
        {
            ["BrowserSession:AllowedOrigins:0"] = BrowserApiFactory.AppOrigin,
            [key] = value,
        });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(expectedMessage, exception.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_non_secure_cookie_cannot_keep_the_secure_prefix_even_in_development()
    {
        using var factory = new BrowserApiFactory("Development", FreightApiFactory.UnreachableDatabase, new Dictionary<string, string?>
        {
            ["BrowserSession:CookieName"] = ProductionCookie,
            ["BrowserSession:SecureCookie"] = "false",
        });

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("requires SecureCookie = true", exception.ToString(), StringComparison.Ordinal);
    }

    private static HttpRequestMessage ConnectionProbe(string peer, string? forwardedFor = "203.0.113.7")
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/_test/connection");
        request.Headers.TryAddWithoutValidation(BrowserApiFactory.RemoteIpHeader, peer);
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Host", "evil.test");
        if (forwardedFor is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        }

        return request;
    }

    private static async Task<TestConnectionController.ConnectionDto> ProbeAsync(FreightApiFactory factory, HttpRequestMessage request) =>
        (await (await Client(factory).SendAsync(request)).Content.ReadFromJsonAsync<TestConnectionController.ConnectionDto>())!;

    [Fact]
    public async Task Forwarded_headers_are_ignored_when_no_proxy_is_configured()
    {
        using var factory = new ProductionBrowserApiFactory();

        // Not even from loopback: the framework's default loopback trust is not used.
        foreach (var peer in new[] { "10.0.0.5", "127.0.0.1" })
        {
            var connection = await ProbeAsync(factory, ConnectionProbe(peer));
            Assert.Equal("http", connection.Scheme);
            Assert.False(connection.IsHttps);
            Assert.Equal(peer, connection.RemoteIp);
            Assert.Equal("localhost", connection.Host);
        }
    }

    [Fact]
    public async Task Forwarded_headers_are_applied_only_from_configured_proxies_and_never_for_the_host()
    {
        using var factory = new BrowserApiFactory("Production", FreightApiFactory.UnreachableDatabase, new Dictionary<string, string?>
        {
            ["BrowserSession:AllowedOrigins:0"] = BrowserApiFactory.AppOrigin,
            ["ReverseProxy:KnownProxies:0"] = "10.0.0.5",
            ["ReverseProxy:KnownNetworks:0"] = "10.1.0.0/16",
        });

        foreach (var proxy in new[] { "10.0.0.5", "10.1.2.3" })
        {
            var trusted = await ProbeAsync(factory, ConnectionProbe(proxy));
            Assert.Equal("https", trusted.Scheme);
            Assert.True(trusted.IsHttps);
            Assert.Equal("203.0.113.7", trusted.RemoteIp);
            Assert.Equal("localhost", trusted.Host); // X-Forwarded-Host is never applied
        }

        var untrusted = await ProbeAsync(factory, ConnectionProbe("10.0.0.9"));
        Assert.Equal("http", untrusted.Scheme);
        Assert.Equal("10.0.0.9", untrusted.RemoteIp);

        // One hop only: a client-supplied X-Forwarded-For prefix cannot choose the client IP.
        var spoofed = await ProbeAsync(factory, ConnectionProbe("10.0.0.5", forwardedFor: "198.51.100.1, 203.0.113.7"));
        Assert.Equal("203.0.113.7", spoofed.RemoteIp);
    }

    [Fact]
    public async Task Origin_check_uses_the_request_origin_header_not_forwarded_host()
    {
        using var factory = new BrowserApiFactory("Production", FreightApiFactory.UnreachableDatabase, new Dictionary<string, string?>
        {
            ["BrowserSession:AllowedOrigins:0"] = BrowserApiFactory.AppOrigin,
            ["ReverseProxy:KnownProxies:0"] = "10.0.0.5",
        });

        var request = Post("/api/auth/refresh-token", origin: "https://evil.test");
        request.Headers.TryAddWithoutValidation(BrowserApiFactory.RemoteIpHeader, "10.0.0.5");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Host", "evil.test");
        request.Headers.TryAddWithoutValidation("X-Forwarded-Proto", "https");

        Assert.Equal(HttpStatusCode.Forbidden, (await Client(factory).SendAsync(request)).StatusCode);
    }
}
