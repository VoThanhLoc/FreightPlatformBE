using Identity.Application.Abstractions;
using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Sessions;
using Identity.Domain.Users;

namespace Identity.UnitTests.Support;

/// <summary>
/// In-memory stand-in for the Identity repositories and unit of work. Aggregates are kept by reference, so a
/// "save" simply records that it happened. SQL Server-specific behaviour (unique indexes, row versions) is covered
/// by the opt-in SQL Server integration tests instead.
/// </summary>
internal sealed class InMemoryIdentityStore : IUserRepository, IUserSessionRepository, IIdentityUnitOfWork
{
    private readonly Queue<SaveOutcome> _plannedOutcomes = new();

    public List<User> Users { get; } = [];

    public List<UserSession> Sessions { get; } = [];

    public Dictionary<Guid, List<string>> RoleCodes { get; } = [];

    public Dictionary<string, List<string>> PermissionsByRole { get; } = [];

    public int SaveCount { get; private set; }

    public void PlanSaveOutcome(SaveOutcome outcome) => _plannedOutcomes.Enqueue(outcome);

    public Task<User?> GetByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.Id == userId));

    public Task<User?> GetByNormalizedEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.NormalizedEmail == normalizedEmail));

    public Task<User?> GetByNormalizedPhoneNumberAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Users.SingleOrDefault(u => u.NormalizedPhoneNumber == normalizedPhoneNumber));

    public Task<UserLookupDto?> FindActiveForLookupAsync(AccountIdentifier identifier, CancellationToken cancellationToken) =>
        Task.FromResult(Users
            .Where(u => u.Status == UserStatus.Active)
            .Where(u => identifier.Email is { } email ? u.NormalizedEmail == email.Normalized : u.NormalizedPhoneNumber == identifier.PhoneNumber?.Normalized)
            .Select(u => new UserLookupDto(u.Id, u.Profile.FullName))
            .SingleOrDefault());

    public Task<bool> IsEmailRegisteredAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(u => u.NormalizedEmail == normalizedEmail));

    public Task<bool> IsPhoneNumberRegisteredAsync(string normalizedPhoneNumber, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(u => u.NormalizedPhoneNumber == normalizedPhoneNumber));

    public Task<IReadOnlyList<string>> GetRoleCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(RoleCodes.TryGetValue(userId, out var roles) ? roles : []);

    public Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>>(
            (RoleCodes.TryGetValue(userId, out var roles) ? roles : [])
                .SelectMany(role => PermissionsByRole.TryGetValue(role, out var permissions) ? permissions : [])
                .Distinct()
                .ToList());

    public void Add(User user) => Users.Add(user);

    public Task<SessionForToken?> FindByRefreshTokenHashAsync(byte[] tokenHash, CancellationToken cancellationToken)
    {
        foreach (var session in Sessions)
        {
            var token = session.RefreshTokens.SingleOrDefault(t => t.TokenHash.AsSpan().SequenceEqual(tokenHash));
            if (token is not null)
            {
                return Task.FromResult<SessionForToken?>(new SessionForToken(session, token.Id));
            }
        }

        return Task.FromResult<SessionForToken?>(null);
    }

    public Task<IReadOnlyList<UserSession>> GetActiveByUserIdAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<UserSession>>(Sessions.Where(s => s.UserId == userId && s.IsActive(now)).ToList());

    public Task<IReadOnlyList<string>?> GetActiveSessionRolesAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<string>?>(
            Sessions.Any(s => s.Id == sessionId && s.UserId == userId && s.IsActive(now))
            && Users.Any(u => u.Id == userId && u.Status == UserStatus.Active)
                ? (RoleCodes.TryGetValue(userId, out var roles) ? roles : [])
                : null);

    public void Add(UserSession session) => Sessions.Add(session);

    public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.FromResult(_plannedOutcomes.Count > 0 ? _plannedOutcomes.Dequeue() : SaveOutcome.Saved);
    }

    public void DiscardChanges()
    {
    }
}
