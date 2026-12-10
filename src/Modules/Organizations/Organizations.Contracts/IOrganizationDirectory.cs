namespace Organizations.Contracts;

/// <summary>
/// Read-only view of organizations and memberships for other modules. The only way another module learns about an
/// organization: it never reads Organizations' tables or references its other projects. What a role allows in another
/// module is decided by that module; this contract only states which roles a user holds.
/// </summary>
public interface IOrganizationDirectory
{
    /// <summary>The organization's public facts, or null when it does not exist.</summary>
    Task<OrganizationInfo?> GetOrganizationAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>
    /// The user's <b>active</b> memberships (suspended and removed memberships are excluded), with the organization's status
    /// and the user's role codes in each.
    /// </summary>
    Task<IReadOnlyList<OrganizationMembershipInfo>> ListActiveMembershipsAsync(Guid userId, CancellationToken cancellationToken);
}
