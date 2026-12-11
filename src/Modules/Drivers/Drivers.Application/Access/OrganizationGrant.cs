namespace Drivers.Application.Access;

/// <summary>An organization the caller is an active member of, with the Drivers permissions their roles give there.</summary>
/// <param name="IsActive">False for a suspended or closed organization: it can read but not change.</param>
public sealed record OrganizationGrant(Guid OrganizationId, IReadOnlySet<string> Permissions, bool IsActive)
{
    public bool Can(string permission) => Permissions.Contains(permission);
}
