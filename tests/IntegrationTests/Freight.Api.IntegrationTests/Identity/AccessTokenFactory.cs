using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Freight.Api.IntegrationTests.Identity;

/// <summary>Forges access tokens to verify that the API rejects invalid ones.</summary>
internal static class AccessTokenFactory
{
    public static string Create(
        string signingKey,
        DateTimeOffset? expires = null,
        string issuer = "FreightPlatform",
        string audience = "FreightPlatform.Clients",
        Guid? userId = null,
        Guid? sessionId = null)
    {
        var expiresAt = expires ?? DateTimeOffset.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = expiresAt.AddMinutes(-15).UtcDateTime,
            NotBefore = expiresAt.AddMinutes(-15).UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = (userId ?? Guid.NewGuid()).ToString(),
                ["sid"] = (sessionId ?? Guid.NewGuid()).ToString(),
                ["jti"] = Guid.NewGuid().ToString("N"),
            },
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        });
    }
}
