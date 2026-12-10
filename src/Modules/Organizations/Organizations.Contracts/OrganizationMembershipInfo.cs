namespace Organizations.Contracts;

/// <summary>A user's active membership of an organization.</summary>
/// <param name="OrganizationStatus">One of <see cref="OrganizationStatusCodes"/>.</param>
/// <param name="RoleCodes">The user's organization-scoped roles there (<see cref="OrganizationRoleCodes"/>).</param>
public sealed record OrganizationMembershipInfo(Guid OrganizationId, string OrganizationType, string OrganizationStatus, IReadOnlyList<string> RoleCodes)
{
    public bool IsOrganizationActive => OrganizationStatus == OrganizationStatusCodes.Active;
}
