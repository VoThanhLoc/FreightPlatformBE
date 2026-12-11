using BuildingBlocks.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Freight.Api.Authentication.BrowserSession;

/// <summary>
/// Reads, writes and deletes the browser refresh cookie. Every write uses the same name, path, SameSite, Secure and
/// HttpOnly attributes and no Domain, so deletion always matches the cookie that was set. Values are never logged.
/// </summary>
public sealed class BrowserRefreshCookie(IOptions<BrowserSessionOptions> options, IDateTimeProvider clock)
{
    private readonly BrowserSessionOptions _options = options.Value;

    public string? Read(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Cookies.TryGetValue(_options.CookieName, out var value) ? value : null;
    }

    /// <summary>Sets the cookie to <paramref name="refreshToken"/>, expiring with the refresh token itself.</summary>
    public void Write(HttpResponse response, string refreshToken, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentException.ThrowIfNullOrEmpty(refreshToken);
        var maxAge = expiresAt - clock.UtcNow;
        var cookie = BaseOptions();
        cookie.Expires = expiresAt;
        cookie.MaxAge = maxAge > TimeSpan.Zero ? maxAge : TimeSpan.Zero;
        response.Cookies.Append(_options.CookieName, refreshToken, cookie);
        NoStore(response);
    }

    /// <summary>Deletes the cookie (expired, empty value) with the attributes it was set with.</summary>
    public void Clear(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(_options.CookieName, BaseOptions());
        NoStore(response);
    }

    private CookieOptions BaseOptions() => new()
    {
        HttpOnly = true,
        Secure = _options.SecureCookie,
        SameSite = _options.SameSite,
        Path = _options.CookiePath,
        Domain = null,
        IsEssential = true,
    };

    // Responses that set or delete the session cookie must never be stored by a cache.
    private static void NoStore(HttpResponse response) => response.Headers.CacheControl = "no-store";
}
