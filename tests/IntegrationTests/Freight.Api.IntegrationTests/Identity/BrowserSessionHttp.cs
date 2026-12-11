using System.Net.Http.Headers;
using System.Text;
using Freight.Api.IntegrationTests.Support;
using Microsoft.Net.Http.Headers;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>Builds browser-mode requests and reads the refresh cookie from responses (cookies are handled by hand).</summary>
internal static class BrowserSessionHttp
{
    public const string ProductionCookie = "__Secure-FreightPlatform.Refresh";

    public const string DevelopmentCookie = "FreightPlatform.Refresh";

    public static HttpRequestMessage Post(
        string path,
        string json = "{}",
        string? cookie = null,
        string? origin = BrowserApiFactory.AppOrigin,
        string? marker = "browser",
        string contentType = "application/json",
        string? fetchSite = "same-origin",
        string cookieName = ProductionCookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, Encoding.UTF8) };
        request.Content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(contentType);
        if (marker is not null)
        {
            request.Headers.TryAddWithoutValidation("X-FP-Client", marker);
        }

        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin);
        }

        if (fetchSite is not null)
        {
            request.Headers.TryAddWithoutValidation("Sec-Fetch-Site", fetchSite);
        }

        if (cookie is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", $"{cookieName}={cookie}");
        }

        return request;
    }

    public static string Login(string identifier, string password) =>
        System.Text.Json.JsonSerializer.Serialize(new { identifier, password, deviceName = "Browser" });

    /// <summary>All Set-Cookie headers of the response that concern <paramref name="name"/>.</summary>
    public static List<SetCookieHeaderValue> SetCookies(HttpResponseMessage response, string name = ProductionCookie) =>
        response.Headers.TryGetValues(HeaderNames.SetCookie, out var values)
            ? SetCookieHeaderValue.ParseList(values.ToList()).Where(c => c.Name.Value == name).ToList()
            : [];

    public static bool HasAnySetCookie(HttpResponseMessage response) => response.Headers.Contains(HeaderNames.SetCookie);

    /// <summary>The single cookie the response sets to a value (not a deletion).</summary>
    public static SetCookieHeaderValue IssuedCookie(HttpResponseMessage response, string name = ProductionCookie)
    {
        var cookie = Assert.Single(SetCookies(response, name));
        Assert.False(string.IsNullOrEmpty(cookie.Value.Value), "the cookie was deleted, not issued");
        return cookie;
    }

    /// <summary>Asserts the response deletes the cookie with the attributes it is issued with.</summary>
    public static void AssertCleared(HttpResponseMessage response, string name = ProductionCookie, bool secure = true)
    {
        var cookie = Assert.Single(SetCookies(response, name));
        Assert.True(string.IsNullOrEmpty(cookie.Value.Value), "the cookie still has a value");
        Assert.True(cookie.Expires < DateTimeOffset.UtcNow, "the deletion must expire the cookie in the past");
        AssertAttributes(cookie, secure);
    }

    public static void AssertAttributes(SetCookieHeaderValue cookie, bool secure = true)
    {
        Assert.True(cookie.HttpOnly, "HttpOnly");
        Assert.Equal(secure, cookie.Secure);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.Equal("/api/auth", cookie.Path.Value);
        Assert.True(cookie.Domain.Value is null, "the cookie must be host-only (no Domain)");
    }

    public static void AssertNoStore(HttpResponseMessage response) =>
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? string.Empty, StringComparison.Ordinal);

    public static AuthenticationHeaderValue Bearer(string accessToken) => new("Bearer", accessToken);
}
