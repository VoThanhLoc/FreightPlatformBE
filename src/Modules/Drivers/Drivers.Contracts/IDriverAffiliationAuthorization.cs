using BuildingBlocks.Contracts;

namespace Drivers.Contracts;

/// <summary>
/// Whether the current user may manage driver affiliations of an organization: exactly the check of creating one (an
/// active membership granting <c>DRIVERS.AFFILIATION.MANAGE</c>, in an active organization). Used by the host to scope
/// lookups that only serve affiliation management. Denials keep the Drivers semantics: <c>Organization.NotFound</c>
/// (unknown, or not a member), <c>Organization.Forbidden</c>, <c>Organization.NotActive</c>.
/// </summary>
public interface IDriverAffiliationAuthorization
{
    Task<ResourceAccessResult> AuthorizeAffiliationManagementAsync(Guid organizationId, CancellationToken cancellationToken);
}
