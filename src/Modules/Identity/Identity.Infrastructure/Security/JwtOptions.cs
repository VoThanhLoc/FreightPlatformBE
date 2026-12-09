using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Identity.Infrastructure.Security;

/// <summary>
/// Access token settings, bound from <c>Jwt</c>. <see cref="SigningKey"/> is a secret: provide it through user secrets
/// (development) or the <c>Jwt__SigningKey</c> environment variable / a secret store; never in appsettings files.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSigningKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    /// <summary>HMAC-SHA256 key; at least 32 bytes (UTF-8). Generate with a CSPRNG, e.g. 64 random bytes in base64.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));

    public IEnumerable<string> Validate()
    {
        if (string.IsNullOrWhiteSpace(Issuer))
        {
            yield return "Jwt:Issuer is required.";
        }

        if (string.IsNullOrWhiteSpace(Audience))
        {
            yield return "Jwt:Audience is required.";
        }

        if (string.IsNullOrWhiteSpace(SigningKey))
        {
            yield return "Jwt:SigningKey is not configured. Development: dotnet user-secrets set \"Jwt:SigningKey\" \"<random 64-byte base64>\" --project src/Host/Freight.Api. Elsewhere: environment variable Jwt__SigningKey or a secret store.";
        }
        else if (Encoding.UTF8.GetByteCount(SigningKey) < MinimumSigningKeyBytes)
        {
            yield return $"Jwt:SigningKey must be at least {MinimumSigningKeyBytes} bytes.";
        }

        if (AccessTokenLifetime < TimeSpan.FromMinutes(1) || AccessTokenLifetime > TimeSpan.FromHours(1))
        {
            yield return "Jwt:AccessTokenLifetime must be between 00:01:00 and 01:00:00 (access tokens must be short-lived).";
        }
    }
}
