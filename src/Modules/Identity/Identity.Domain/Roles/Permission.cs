using BuildingBlocks.Domain;

namespace Identity.Domain.Roles;

/// <summary>
/// A fine-grained permission, coded <c>MODULE.RESOURCE.ACTION</c> (for example <c>IDENTITY.USER.READ</c>).
/// Other modules add their own permissions as they are implemented.
/// </summary>
public sealed class Permission : Entity<Guid>
{
    public const int CodeMaxLength = 100;

    private Permission(Guid id, string code, string name, string description, string module, DateTimeOffset createdAt)
        : base(id)
    {
        Code = code;
        Name = name;
        Description = description;
        Module = module;
        CreatedAt = createdAt;
    }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    public string Module { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Permission Create(Guid id, string code, string name, string description, string module, DateTimeOffset createdAt) =>
        new(id, code, name, description, module, createdAt);
}
