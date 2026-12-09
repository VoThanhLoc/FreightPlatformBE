using BuildingBlocks.Domain;

namespace Identity.Domain.Roles;

/// <summary>
/// A global, platform-wide role. Business roles (shipper, driver, dispatcher, ...) are NOT global roles: they belong
/// to organization membership or business profiles in later modules.
/// </summary>
public sealed class Role : AggregateRoot<Guid>
{
    public const int CodeMaxLength = 50;

    private readonly List<RolePermission> _permissions = [];

    private Role(Guid id, string code, string name, string description, bool isSystemRole, DateTimeOffset createdAt)
        : base(id)
    {
        Code = code;
        Name = name;
        Description = description;
        IsSystemRole = isSystemRole;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    /// <summary>System roles are seeded by migrations and cannot be removed or renamed.</summary>
    public bool IsSystemRole { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<RolePermission> Permissions => _permissions.AsReadOnly();

    public static Role Create(Guid id, string code, string name, string description, bool isSystemRole, DateTimeOffset now) =>
        new(id, code, name, description, isSystemRole, now);
}
