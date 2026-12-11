namespace Freight.Api.Authentication.BrowserSession;

/// <summary>
/// Browser session transport (configuration section <c>BrowserSession</c>): how the refresh token of a browser client
/// (Angular Portal and Admin, same origin) is carried in an HttpOnly cookie instead of the response body. Validated at
/// startup by <see cref="BrowserSessionOptionsValidator"/>. The cookie never has a <c>Domain</c> attribute (host-only).
/// </summary>
public sealed class BrowserSessionOptions
{
    public const string SectionName = "BrowserSession";

    /// <summary>Cookie name. The <c>__Secure-</c> prefix makes browsers refuse the cookie unless it is <c>Secure</c> and set over HTTPS.</summary>
    public string CookieName { get; set; } = "__Secure-FreightPlatform.Refresh";

    /// <summary>Cookie path: the cookie is only sent to the authentication endpoints.</summary>
    public string CookiePath { get; set; } = "/api/auth";

    /// <summary><c>Lax</c> or <c>Strict</c>; <c>None</c> is refused (the topology is same-origin).</summary>
    public SameSiteMode SameSite { get; set; } = SameSiteMode.Lax;

    /// <summary>Whether the cookie carries <c>Secure</c>. Must be true outside the Development environment.</summary>
    public bool SecureCookie { get; set; } = true;

    /// <summary>
    /// Exact origins (<c>scheme://host[:port]</c>, lower case, no path, no wildcard) allowed to use browser mode. Empty:
    /// browser mode is unavailable (every browser-mode request is refused) while native clients keep working.
    /// </summary>
    public string[] AllowedOrigins { get; set; } = [];
}
