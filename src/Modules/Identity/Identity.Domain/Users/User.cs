using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

/// <summary>
/// An individual account (credentials and account state). A user is not an organization; organization membership and
/// organization-scoped roles belong to the Organizations module.
/// </summary>
public sealed class User : AggregateRoot<Guid>
{
    private readonly List<UserRole> _roles = [];

    private User(Guid id, string passwordHash, DateTimeOffset createdAt)
        : base(id)
    {
        PasswordHash = passwordHash;
        Status = UserStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public string? Email { get; private set; }

    public string? NormalizedEmail { get; private set; }

    public string? PhoneNumber { get; private set; }

    public string? NormalizedPhoneNumber { get; private set; }

    public string PasswordHash { get; private set; }

    public UserStatus Status { get; private set; }

    public bool EmailVerified { get; private set; }

    public bool PhoneVerified { get; private set; }

    public int FailedLoginAttempts { get; private set; }

    public DateTimeOffset? LockoutEnd { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public UserProfile Profile { get; private set; } = null!;

    public IReadOnlyCollection<UserRole> Roles => _roles.AsReadOnly();

    /// <summary>
    /// Creates a new account. At least one identifier is required. The account starts <see cref="UserStatus.Active"/>,
    /// unverified, and without any role: public registration never grants privileges.
    /// </summary>
    public static User Register(EmailAddress? email, PhoneNumber? phoneNumber, string passwordHash, string fullName, DateTimeOffset now)
    {
        if (email is null && phoneNumber is null)
        {
            throw new DomainException("User.IdentifierRequired", "An e-mail address or a phone number is required.");
        }

        if (string.IsNullOrWhiteSpace(passwordHash))
        {
            throw new DomainException("User.PasswordHashRequired", "A password hash is required.");
        }

        var user = new User(Guid.CreateVersion7(), passwordHash, now)
        {
            Email = email?.Value,
            NormalizedEmail = email?.Normalized,
            PhoneNumber = phoneNumber?.Normalized,
            NormalizedPhoneNumber = phoneNumber?.Normalized,
        };
        user.Profile = UserProfile.Create(user.Id, fullName, now);
        return user;
    }

    public bool IsLockedOut(DateTimeOffset now) => LockoutEnd is { } end && end > now;

    /// <summary>
    /// Records a failed sign-in. When <paramref name="maxFailedAttempts"/> is reached the account is locked until
    /// <c>now + lockoutDuration</c> and the counter restarts, so the next window starts fresh once the lockout ends.
    /// </summary>
    public void RecordFailedLogin(DateTimeOffset now, int maxFailedAttempts, TimeSpan lockoutDuration)
    {
        if (maxFailedAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxFailedAttempts));
        }

        if (LockoutEnd is { } end && end <= now)
        {
            LockoutEnd = null;
        }

        FailedLoginAttempts++;
        if (FailedLoginAttempts >= maxFailedAttempts)
        {
            LockoutEnd = now + lockoutDuration;
            FailedLoginAttempts = 0;
        }

        UpdatedAt = now;
    }

    public void RecordSuccessfulLogin(DateTimeOffset now)
    {
        FailedLoginAttempts = 0;
        LockoutEnd = null;
        LastLoginAt = now;
        UpdatedAt = now;
    }

    public void ChangePasswordHash(string newPasswordHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(newPasswordHash))
        {
            throw new DomainException("User.PasswordHashRequired", "A password hash is required.");
        }

        PasswordHash = newPasswordHash;
        UpdatedAt = now;
    }

    public void Suspend(DateTimeOffset now)
    {
        Status = UserStatus.Suspended;
        UpdatedAt = now;
    }

    public void Reactivate(DateTimeOffset now)
    {
        Status = UserStatus.Active;
        UpdatedAt = now;
    }

    /// <summary>Assigns a global role. Idempotent. Only reachable from administrative workflows, never from registration.</summary>
    public void AssignRole(Guid roleId, Guid? assignedByUserId, DateTimeOffset now)
    {
        if (_roles.Any(r => r.RoleId == roleId))
        {
            return;
        }

        _roles.Add(UserRole.Create(Id, roleId, now, assignedByUserId));
        UpdatedAt = now;
    }
}
