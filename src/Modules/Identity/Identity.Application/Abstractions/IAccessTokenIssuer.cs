namespace Identity.Application.Abstractions;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

public interface IAccessTokenIssuer
{
    /// <summary>Issues a signed access token for <paramref name="userId"/> bound to session <paramref name="sessionId"/>.</summary>
    AccessToken Issue(Guid userId, Guid sessionId, IReadOnlyCollection<string> roleCodes);
}
