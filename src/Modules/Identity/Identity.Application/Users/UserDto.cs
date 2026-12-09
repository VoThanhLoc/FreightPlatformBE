using Identity.Domain.Users;

namespace Identity.Application.Users;

/// <summary>Safe projection of an account. Never contains password or token hashes.</summary>
public sealed record UserDto(
    Guid Id,
    string? Email,
    bool EmailVerified,
    string? PhoneNumber,
    bool PhoneVerified,
    string Status,
    string FullName,
    string? AvatarUrl,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions)
{
    public static UserDto From(User user, IReadOnlyList<string> roles, IReadOnlyList<string> permissions) =>
        new(
            user.Id,
            user.Email,
            user.EmailVerified,
            user.PhoneNumber,
            user.PhoneVerified,
            user.Status.ToString(),
            user.Profile.FullName,
            user.Profile.AvatarUrl,
            user.CreatedAt,
            user.LastLoginAt,
            roles,
            permissions);
}
