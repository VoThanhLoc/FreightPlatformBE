using Microsoft.Extensions.Options;

namespace Freight.Api.Authentication.BrowserSession;

/// <summary>
/// Fails startup on an unsafe browser-session configuration: a non-Secure cookie outside Development, a cookie prefix whose
/// browser rules would be violated, <c>SameSite=None</c>, a path the authentication endpoints are not under, or an origin
/// that is not an exact, canonical <c>scheme://host[:port]</c> (HTTPS outside Development).
/// </summary>
internal sealed class BrowserSessionOptionsValidator(IHostEnvironment environment) : IValidateOptions<BrowserSessionOptions>
{
    private const string AuthEndpointsPath = "/api/auth/";

    public ValidateOptionsResult Validate(string? name, BrowserSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        var development = environment.IsDevelopment();

        if (string.IsNullOrWhiteSpace(options.CookieName) || !options.CookieName.All(IsCookieNameChar))
        {
            failures.Add("BrowserSession:CookieName must be a non-empty cookie name token.");
        }

        if (!options.SecureCookie && !development)
        {
            failures.Add("BrowserSession:SecureCookie must be true outside the Development environment.");
        }

        var cookieName = options.CookieName ?? string.Empty;
        if ((cookieName.StartsWith("__Secure-", StringComparison.Ordinal) || cookieName.StartsWith("__Host-", StringComparison.Ordinal)) && !options.SecureCookie)
        {
            failures.Add("BrowserSession:CookieName uses a __Secure-/__Host- prefix, which requires SecureCookie = true.");
        }

        if (cookieName.StartsWith("__Host-", StringComparison.Ordinal) && options.CookiePath != "/")
        {
            failures.Add("BrowserSession:CookieName uses the __Host- prefix, which requires CookiePath = \"/\".");
        }

        if (string.IsNullOrEmpty(options.CookiePath) || options.CookiePath[0] != '/' || options.CookiePath.IndexOfAny([';', ',', ' ']) >= 0
            || !AuthEndpointsPath.StartsWith(options.CookiePath.TrimEnd('/') + "/", StringComparison.Ordinal))
        {
            failures.Add("BrowserSession:CookiePath must be an absolute path that contains /api/auth (for example /api/auth).");
        }

        if (options.SameSite is not (SameSiteMode.Lax or SameSiteMode.Strict))
        {
            failures.Add("BrowserSession:SameSite must be Lax or Strict.");
        }

        foreach (var origin in options.AllowedOrigins ?? [])
        {
            if (!IsCanonicalOrigin(origin, development))
            {
                failures.Add($"BrowserSession:AllowedOrigins contains '{origin}': use an exact, lower-case scheme://host[:port] " +
                    "without path or wildcard (https outside Development).");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    /// <summary>The form browsers send in the <c>Origin</c> header: scheme, host and non-default port only.</summary>
    internal static bool IsCanonicalOrigin(string? origin, bool allowHttp)
    {
        if (string.IsNullOrWhiteSpace(origin) || origin.Contains('*', StringComparison.Ordinal)
            || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        var schemeAllowed = uri.Scheme == Uri.UriSchemeHttps || (allowHttp && uri.Scheme == Uri.UriSchemeHttp);
        return schemeAllowed && string.Equals(origin, uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant(), StringComparison.Ordinal);
    }

    // RFC 6265 cookie-name: a token (visible ASCII except separators).
    private static bool IsCookieNameChar(char c) => c is > ' ' and < (char)127 && !"()<>@,;:\\\"/[]?={}".Contains(c, StringComparison.Ordinal);
}
