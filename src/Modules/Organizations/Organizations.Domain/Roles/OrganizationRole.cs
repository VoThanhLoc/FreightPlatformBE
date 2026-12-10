using BuildingBlocks.Domain;

namespace Organizations.Domain.Roles;

/// <summary>
/// A role defined inside one organization. Every organization gets the seven default roles at creation
/// (<see cref="OrganizationRoleCodes"/>); codes and names are unique within the organization. What a role allows is defined
/// by <see cref="OrganizationRolePolicy"/>.
/// </summary>
public sealed class OrganizationRole : Entity<Guid>
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    private OrganizationRole(Guid id, Guid organizationId, string code, string name, string description, bool isSystemRole, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationId = organizationId;
        Code = code;
        Name = name;
        Description = description;
        IsSystemRole = isSystemRole;
        CreatedAt = createdAt;
    }

    public Guid OrganizationId { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    /// <summary>Default roles cannot be renamed or removed.</summary>
    public bool IsSystemRole { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    internal static OrganizationRole CreateDefault(Guid organizationId, string code, DateTimeOffset now)
    {
        var (name, description) = code switch
        {
            OrganizationRoleCodes.Owner => ("Owner", "Full control of the organization. Transferred only by an explicit ownership transfer."),
            OrganizationRoleCodes.Admin => ("Administrator", "Manages the organization profile, members, roles, invitations, documents and addresses."),
            OrganizationRoleCodes.Manager => ("Manager", "Invites members and manages addresses; reads members, invitations and documents."),
            OrganizationRoleCodes.Dispatcher => ("Dispatcher", "Plans transport work; reads members and addresses."),
            OrganizationRoleCodes.Accountant => ("Accountant", "Handles the commercial side; reads documents."),
            OrganizationRoleCodes.Driver => ("Driver", "Drives for the organization."),
            OrganizationRoleCodes.Member => ("Member", "Basic membership with read access to the organization profile."),
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Not a default organization role."),
        };

        return new OrganizationRole(Guid.CreateVersion7(), organizationId, code, name, description, isSystemRole: true, now);
    }
}
