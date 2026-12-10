namespace Organizations.Domain.Roles;

/// <summary>
/// Organization-scoped permissions (<c>MODULE.RESOURCE.ACTION</c>). They are evaluated against the caller's roles in the
/// organization being accessed, never globally; read access is always a separate permission from management.
/// </summary>
public static class OrganizationPermissions
{
    public const string OrganizationRead = "ORGANIZATIONS.ORGANIZATION.READ";
    public const string OrganizationUpdate = "ORGANIZATIONS.ORGANIZATION.UPDATE";
    public const string MemberRead = "ORGANIZATIONS.MEMBER.READ";
    public const string MemberManage = "ORGANIZATIONS.MEMBER.MANAGE";
    public const string RoleAssign = "ORGANIZATIONS.ROLE.ASSIGN";
    public const string OwnershipTransfer = "ORGANIZATIONS.OWNERSHIP.TRANSFER";
    public const string InvitationRead = "ORGANIZATIONS.INVITATION.READ";
    public const string InvitationManage = "ORGANIZATIONS.INVITATION.MANAGE";
    public const string DocumentRead = "ORGANIZATIONS.DOCUMENT.READ";
    public const string DocumentManage = "ORGANIZATIONS.DOCUMENT.MANAGE";
    public const string AddressRead = "ORGANIZATIONS.ADDRESS.READ";
    public const string AddressManage = "ORGANIZATIONS.ADDRESS.MANAGE";
}
