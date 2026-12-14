using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Users;

namespace Identity.Application.Abstractions;

public interface IUserRepository
{
    /// <summary>Loads the user aggregate (with profile and role assignments), tracked for changes.</summary>
    Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<User?> GetByNormalizedPhoneNumberAsync(string normalizedPhoneNumber, CancellationToken cancellationToken);

    /// <summary>
    /// The id and full name of the <b>active</b> account with this e-mail address or phone number (read-only projection, no
    /// tracking); null when none exists or it is suspended.
    /// </summary>
    Task<UserLookupDto?> FindActiveForLookupAsync(AccountIdentifier identifier, CancellationToken cancellationToken);

    Task<bool> IsEmailRegisteredAsync(string normalizedEmail, CancellationToken cancellationToken);

    Task<bool> IsPhoneNumberRegisteredAsync(string normalizedPhoneNumber, CancellationToken cancellationToken);

    /// <summary>Codes of the global roles assigned to the user.</summary>
    Task<IReadOnlyList<string>> GetRoleCodesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Codes of the permissions granted to the user through their global roles.</summary>
    Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid userId, CancellationToken cancellationToken);

    void Add(User user);
}
