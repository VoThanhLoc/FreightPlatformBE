namespace Identity.Domain.Roles;

public sealed class RolePermission
{
    private RolePermission(Guid roleId, Guid permissionId, DateTimeOffset assignedAt)
    {
        RoleId = roleId;
        PermissionId = permissionId;
        AssignedAt = assignedAt;
    }

    public Guid RoleId { get; private set; }

    public Guid PermissionId { get; private set; }

    public DateTimeOffset AssignedAt { get; private set; }

    public static RolePermission Create(Guid roleId, Guid permissionId, DateTimeOffset assignedAt) => new(roleId, permissionId, assignedAt);
}
