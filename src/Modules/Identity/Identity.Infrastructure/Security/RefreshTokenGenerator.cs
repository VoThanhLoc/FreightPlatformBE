using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Identity.Application.Abstractions;

namespace Identity.Infrastructure.Security;

/// <summary>
/// 256-bit random refresh tokens (base64url, 43 characters) from the OS CSPRNG. Stored as SHA-256: the token has full
/// entropy, so a fast hash is sufficient and allows an indexed look-up.
/// </summary>
internal sealed class RefreshTokenGenerator : IRefreshTokenGenerator
{
    private const int TokenBytes = 32;
    private const int EncodedLength = 43;

    public GeneratedRefreshToken Generate()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        return new GeneratedRefreshToken(value, Hash(value));
    }

    public byte[]? ComputeHash(string refreshToken)
    {
        if (refreshToken is not { Length: EncodedLength } || !Base64Url.IsValid(refreshToken))
        {
            return null;
        }

        return Hash(refreshToken);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.ASCII.GetBytes(value));
}
