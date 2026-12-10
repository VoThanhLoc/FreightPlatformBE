namespace Organizations.Domain.Invitations;

/// <summary>A role the invited person receives on acceptance.</summary>
public sealed class OrganizationInvitationRole
{
    private OrganizationInvitationRole(Guid organizationInvitationId, Guid organizationRoleId)
    {
        OrganizationInvitationId = organizationInvitationId;
        OrganizationRoleId = organizationRoleId;
    }

    public Guid OrganizationInvitationId { get; private set; }

    public Guid OrganizationRoleId { get; private set; }

    internal static OrganizationInvitationRole Create(Guid invitationId, Guid roleId) => new(invitationId, roleId);
}
