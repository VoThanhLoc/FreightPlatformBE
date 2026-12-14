using Organizations.Domain.Common;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Organizations;

/// <summary>
/// An organization as the directory shows it to non-members: identity and type only. Never the tax code, contact details,
/// members, status or dates.
/// </summary>
public sealed record OrganizationLookupDto(Guid Id, string OrganizationCode, string OrganizationName, string OrganizationType)
{
    public static OrganizationLookupDto From(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return new OrganizationLookupDto(organization.Id, organization.OrganizationCode, organization.OrganizationName, EnumCode.ToCode(organization.OrganizationType));
    }
}
