namespace Organizations.Domain.Members;

/// <summary>
/// Membership lifecycle: <c>Active ⇄ Suspended → Removed</c>. Removed is terminal; the row is kept as history and a user who
/// joins again gets a new membership.
/// </summary>
public enum OrganizationMemberStatus
{
    /// <summary>Acts for the organization with the permissions of their roles.</summary>
    Active = 1,

    /// <summary>Temporarily blocked: no access to the organization; roles are kept and apply again on reactivation.</summary>
    Suspended = 2,

    /// <summary>Left or was removed. Terminal.</summary>
    Removed = 3,
}
