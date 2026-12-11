using Identity.Application.Authentication;
using Identity.Application.Users;

namespace Freight.Api.Controllers.Auth;

/// <summary>
/// Browser-mode login and refresh response: <see cref="AuthTokensDto"/> without the refresh token, which travels only in
/// the HttpOnly cookie. <c>RefreshTokenExpiresAt</c> (not secret) tells the client when the cookie lapses.
/// </summary>
public sealed record BrowserAuthResponse(
    string TokenType,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    DateTimeOffset RefreshTokenExpiresAt,
    Guid SessionId,
    UserDto User)
{
    public static BrowserAuthResponse From(AuthTokensDto tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return new(tokens.TokenType, tokens.AccessToken, tokens.AccessTokenExpiresAt, tokens.RefreshTokenExpiresAt, tokens.SessionId, tokens.User);
    }
}
