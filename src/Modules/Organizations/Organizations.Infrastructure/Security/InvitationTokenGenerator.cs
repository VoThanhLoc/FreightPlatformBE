using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Organizations.Application.Abstractions;

namespace Organizations.Infrastructure.Security;

/// <summary>
/// 256-bit random invitation tokens (base64url, 43 characters) from the OS CSPRNG, stored as SHA-256. The token has full
/// entropy, so a fast hash is sufficient and allows an indexed look-up. Same scheme as Identity's refresh tokens.
/// </summary>
internal sealed class InvitationTokenGenerator : IInvitationTokenGenerator
{
    private const int TokenBytes = 32;
    private const int EncodedLength = 43;

    public GeneratedInvitationToken Generate()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        return new GeneratedInvitationToken(value, Hash(value));
    }

    public byte[]? ComputeHash(string? token) =>
        token is { Length: EncodedLength } && Base64Url.IsValid(token) ? Hash(token) : null;

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.ASCII.GetBytes(value));
}
