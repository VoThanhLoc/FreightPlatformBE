namespace Identity.Contracts;

/// <summary>
/// Read-only view of Identity accounts for other modules. The only way another module learns anything about a user:
/// it never reads Identity's tables or references its other projects. Never exposes credentials, tokens or hashes.
/// </summary>
public interface IUserDirectory
{
    /// <summary>The account's identity facts, or null when no such account exists.</summary>
    Task<UserIdentity?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Full names of the given accounts; unknown ids are absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetFullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
