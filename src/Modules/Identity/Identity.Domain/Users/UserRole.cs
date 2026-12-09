namespace Identity.Domain.Users;

/// <summary>Assignment of a global (platform-wide) role to a user.</summary>
public sealed class UserRole
{
    private UserRole(Guid userId, Guid roleId, DateTimeOffset assignedAt, Guid? assignedByUserId)
    {
        UserId = userId;
        RoleId = roleId;
        AssignedAt = assignedAt;
        AssignedByUserId = assignedByUserId;
    }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }

    public DateTimeOffset AssignedAt { get; private set; }

    /// <summary>The administrator who assigned the role; null for assignments made outside the application (e.g. initial bootstrap).</summary>
    public Guid? AssignedByUserId { get; private set; }

    internal static UserRole Create(Guid userId, Guid roleId, DateTimeOffset assignedAt, Guid? assignedByUserId) =>
        new(userId, roleId, assignedAt, assignedByUserId);
}
