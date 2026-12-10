using BuildingBlocks.Domain;

namespace Organizations.Domain.Members;

/// <summary>
/// A user's membership of one organization. The user is an Identity account referenced by <see cref="UserId"/> only (no
/// cross-module foreign key). Changed only through its <see cref="Organizations.Organization"/>, which protects the
/// invariants that span members (one membership per user, at least one active OWNER).
/// </summary>
public sealed class OrganizationMember : Entity<Guid>
{
    private readonly List<OrganizationMemberRole> _roles = [];

    // Also used by EF Core when materializing; the remaining properties are set from the database.
    private OrganizationMember(Guid id, Guid organizationId, Guid userId, DateTimeOffset createdAt)
        : base(id)
    {
        OrganizationId = organizationId;
        UserId = userId;
        Status = OrganizationMemberStatus.Active;
        JoinedAt = createdAt;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid OrganizationId { get; private set; }

    public Guid UserId { get; private set; }

    public OrganizationMemberStatus Status { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public DateTimeOffset? SuspendedAt { get; private set; }

    public DateTimeOffset? LeftAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Role assignments. Kept after removal as part of the membership history.</summary>
    public IReadOnlyCollection<OrganizationMemberRole> Roles => _roles.AsReadOnly();

    public bool IsActive => Status == OrganizationMemberStatus.Active;

    public bool HasRole(Guid roleId) => _roles.Any(r => r.OrganizationRoleId == roleId);

    internal static OrganizationMember Create(Guid organizationId, Guid userId, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), organizationId, userId, now);

    internal void Suspend(DateTimeOffset now)
    {
        if (Status != OrganizationMemberStatus.Active)
        {
            throw new DomainException("OrganizationMember.NotActive", "Only an active member can be suspended.");
        }

        Status = OrganizationMemberStatus.Suspended;
        SuspendedAt = now;
        UpdatedAt = now;
    }

    internal void Reactivate(DateTimeOffset now)
    {
        if (Status != OrganizationMemberStatus.Suspended)
        {
            throw new DomainException("OrganizationMember.NotSuspended", "Only a suspended member can be reactivated.");
        }

        Status = OrganizationMemberStatus.Active;
        SuspendedAt = null;
        UpdatedAt = now;
    }

    internal void Remove(DateTimeOffset now)
    {
        if (Status == OrganizationMemberStatus.Removed)
        {
            throw new DomainException("OrganizationMember.AlreadyRemoved", "The member has already been removed.");
        }

        Status = OrganizationMemberStatus.Removed;
        LeftAt = now;
        UpdatedAt = now;
    }

    /// <summary>Adds a role assignment. Idempotent: returns false when the member already has the role.</summary>
    internal bool AddRole(Guid roleId, Guid? assignedByUserId, DateTimeOffset now)
    {
        if (HasRole(roleId))
        {
            return false;
        }

        _roles.Add(OrganizationMemberRole.Create(Id, roleId, now, assignedByUserId));
        UpdatedAt = now;
        return true;
    }

    /// <summary>Removes a role assignment. Returns false when the member did not have the role.</summary>
    internal bool RemoveRole(Guid roleId, DateTimeOffset now)
    {
        var assignment = _roles.SingleOrDefault(r => r.OrganizationRoleId == roleId);
        if (assignment is null)
        {
            return false;
        }

        _roles.Remove(assignment);
        UpdatedAt = now;
        return true;
    }
}
