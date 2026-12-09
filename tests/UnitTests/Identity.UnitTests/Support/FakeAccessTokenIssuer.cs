using Identity.Application.Abstractions;

namespace Identity.UnitTests.Support;

internal sealed class FakeAccessTokenIssuer(FakeClock clock) : IAccessTokenIssuer
{
    public List<(Guid UserId, Guid SessionId, IReadOnlyCollection<string> Roles)> Issued { get; } = [];

    public AccessToken Issue(Guid userId, Guid sessionId, IReadOnlyCollection<string> roleCodes)
    {
        Issued.Add((userId, sessionId, roleCodes));
        return new AccessToken($"access-{Issued.Count}", clock.UtcNow.AddMinutes(15));
    }
}
