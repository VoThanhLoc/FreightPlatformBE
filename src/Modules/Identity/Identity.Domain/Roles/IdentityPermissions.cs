namespace Identity.Domain.Roles;

/// <summary>Permissions owned by the Identity module. Only permissions that are enforced by an endpoint are defined.</summary>
public static class IdentityPermissions
{
    /// <summary>Read any user's account details (administrative).</summary>
    public const string UserRead = "IDENTITY.USER.READ";
}
