namespace Freight.Api.Authentication.BrowserSession;

/// <summary>
/// The client-mode selector of the authentication endpoints that read, set or delete the refresh cookie (login,
/// refresh-token, logout, logout-all).
/// <list type="bullet">
/// <item>Header absent: <b>native mode</b> (Flutter and other native clients), the original contract: the refresh token
/// travels in the JSON body and the refresh cookie is neither read nor set.</item>
/// <item><c>X-FP-Client: browser</c> (exactly one value, exactly <c>browser</c>): <b>browser mode</b>: the refresh token
/// travels only in the HttpOnly cookie. The request must also pass <see cref="BrowserClientGuardFilter"/>.</item>
/// <item>Any other value: 400 <c>Auth.ClientModeInvalid</c>.</item>
/// </list>
/// The header selects a transport; it is not a secret and not, on its own, CSRF protection.
/// </summary>
public static class BrowserClient
{
    public const string HeaderName = "X-FP-Client";

    public const string HeaderValue = "browser";

    /// <summary>Whether the request selects browser mode (the guard filter has already validated the value).</summary>
    public static bool IsSelected(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.Headers.ContainsKey(HeaderName);
    }
}
