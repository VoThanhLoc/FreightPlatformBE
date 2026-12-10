using Identity.Contracts;
using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

/// <summary>Implements Identity's public <see cref="IUserDirectory"/> contract with read-only projections (no tracking).</summary>
internal sealed class UserDirectory(IdentityDbContext context) : IUserDirectory
{
    private const int MaxBatchSize = 500;

    public Task<UserIdentity?> GetUserAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserIdentity(
                u.Id,
                u.NormalizedEmail,
                u.EmailVerified,
                u.NormalizedPhoneNumber,
                u.PhoneVerified,
                u.Status == UserStatus.Active,
                u.Profile.FullName))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetFullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        if (userIds.Count > MaxBatchSize)
        {
            throw new ArgumentOutOfRangeException(nameof(userIds), $"At most {MaxBatchSize} users can be looked up at once.");
        }

        var ids = userIds.Distinct().ToList();
        return await context.UserProfiles
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, p => p.FullName, cancellationToken);
    }
}
