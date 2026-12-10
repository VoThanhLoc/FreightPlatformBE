using Organizations.Domain.Organizations;

namespace Organizations.Application.Common;

/// <summary>An organization (profile only) together with the user's active membership in it.</summary>
public sealed record UserOrganization(Organization Organization, Guid MemberId, IReadOnlyList<string> RoleCodes);
