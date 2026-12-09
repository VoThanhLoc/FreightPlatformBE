using BuildingBlocks.Domain;

namespace Identity.Domain.Users;

/// <summary>
/// Personal information, kept separate from credentials. Deliberately minimal: only what the product needs today.
/// </summary>
public sealed class UserProfile : Entity<Guid>
{
    public const int FullNameMaxLength = 200;
    public const int AvatarUrlMaxLength = 2048;

    private UserProfile(Guid id, Guid userId, string fullName, DateTimeOffset createdAt)
        : base(id)
    {
        UserId = userId;
        FullName = fullName;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid UserId { get; private set; }

    public string FullName { get; private set; }

    public string? AvatarUrl { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    internal static UserProfile Create(Guid userId, string fullName, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), userId, NormalizeFullName(fullName), now);

    public static string NormalizeFullName(string fullName)
    {
        var normalized = string.Join(' ', (fullName ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length is 0 or > FullNameMaxLength)
        {
            throw new DomainException("User.FullNameInvalid", $"Full name is required and must be at most {FullNameMaxLength} characters.");
        }

        return normalized;
    }
}
