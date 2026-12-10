namespace Organizations.Contracts;

/// <summary>Public facts about an organization.</summary>
/// <param name="OrganizationType">SHIPPER, TRANSPORT_COMPANY, WAREHOUSE_OPERATOR or OTHER.</param>
/// <param name="Status">One of <see cref="OrganizationStatusCodes"/>.</param>
public sealed record OrganizationInfo(Guid OrganizationId, string OrganizationCode, string OrganizationName, string OrganizationType, string Status)
{
    public bool IsActive => Status == OrganizationStatusCodes.Active;
}
