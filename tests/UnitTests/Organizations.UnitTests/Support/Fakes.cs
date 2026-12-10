using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Application.Abstractions;
using Identity.Contracts;
using Organizations.Application.Abstractions;

namespace Organizations.UnitTests.Support;

internal sealed class FakeClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    public void Advance(TimeSpan by) => UtcNow += by;
}

/// <summary>The "authenticated" user of the current call; switch it to act as someone else.</summary>
internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }

    public bool IsAuthenticated => UserId is not null;
}

internal sealed class FakeUserDirectory : IUserDirectory
{
    public Dictionary<Guid, UserIdentity> Users { get; } = [];

    public Task<UserIdentity?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.GetValueOrDefault(userId));

    public Task<IReadOnlyDictionary<Guid, string>> GetFullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.Where(Users.ContainsKey).Distinct().ToDictionary(id => id, id => Users[id].FullName));
}

/// <summary>Same scheme as the real generator: 32 random bytes, base64url, SHA-256.</summary>
internal sealed class FakeInvitationTokenGenerator : IInvitationTokenGenerator
{
    public GeneratedInvitationToken Generate()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        return new GeneratedInvitationToken(value, SHA256.HashData(Encoding.ASCII.GetBytes(value)));
    }

    public byte[]? ComputeHash(string? token) =>
        token is { Length: 43 } && Base64Url.IsValid(token) ? SHA256.HashData(Encoding.ASCII.GetBytes(token)) : null;
}
