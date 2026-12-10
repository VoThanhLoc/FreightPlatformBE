namespace Organizations.Domain.Members;

/// <summary>Assignment of one organization role to one membership.</summary>
public sealed class OrganizationMemberRole
{
    private OrganizationMemberRole(Guid organizationMemberId, Guid organizationRoleId, DateTimeOffset assignedAt, Guid? assignedByUserId)
    {
        OrganizationMemberId = organizationMemberId;
        OrganizationRoleId = organizationRoleId;
        AssignedAt = assignedAt;
        AssignedByUserId = assignedByUserId;
    }

    public Guid OrganizationMemberId { get; private set; }

    public Guid OrganizationRoleId { get; private set; }

    public DateTimeOffset AssignedAt { get; private set; }

    /// <summary>The user who granted the role (the creator for the initial OWNER, the inviter for invitation roles).</summary>
    public Guid? AssignedByUserId { get; private set; }

    internal static OrganizationMemberRole Create(Guid memberId, Guid roleId, DateTimeOffset assignedAt, Guid? assignedByUserId) =>
        new(memberId, roleId, assignedAt, assignedByUserId);
}
