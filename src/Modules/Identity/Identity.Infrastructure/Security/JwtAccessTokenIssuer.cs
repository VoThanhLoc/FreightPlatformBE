using BuildingBlocks.Application.Abstractions;
using Identity.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Issues HS256 access tokens. Claims: <c>sub</c> (user id), <c>jti</c>, <c>sid</c> (session id), <c>iat</c>/<c>nbf</c>/<c>exp</c>,
/// <c>iss</c>, <c>aud</c> and one <c>role</c> per assigned global role. No personal data (e-mail, phone, name) is included.
/// </summary>
internal sealed class JwtAccessTokenIssuer(IOptions<JwtOptions> options, IDateTimeProvider clock) : IAccessTokenIssuer
{
    private static readonly JsonWebTokenHandler Handler = new();

    public AccessToken Issue(Guid userId, Guid sessionId, IReadOnlyCollection<string> roleCodes)
    {
        var settings = options.Value;
        var now = clock.UtcNow;
        var expiresAt = now + settings.AccessTokenLifetime;

        var claims = new Dictionary<string, object>
        {
            [AccessTokenClaims.Subject] = userId.ToString(),
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            [AccessTokenClaims.SessionId] = sessionId.ToString(),
        };
        if (roleCodes.Count > 0)
        {
            claims[AccessTokenClaims.Role] = roleCodes.ToArray();
        }

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = claims,
            SigningCredentials = new SigningCredentials(settings.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
        });

        return new AccessToken(token, expiresAt);
    }
}
