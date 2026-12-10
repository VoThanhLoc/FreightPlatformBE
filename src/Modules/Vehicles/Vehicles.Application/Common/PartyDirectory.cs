using Identity.Contracts;
using Organizations.Contracts;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Common;

/// <summary>Checks references to other modules' users and organizations through their public contracts only.</summary>
public sealed class PartyDirectory(IUserDirectory users, IOrganizationDirectory organizations)
{
    /// <summary>Whether the user account or organization exists and is active.</summary>
    public async Task<bool> ExistsAndActiveAsync(PartyReference party, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(party);
        return party.Type switch
        {
            PartyType.User => (await users.GetUserAsync(party.Id, cancellationToken))?.IsActive == true,
            PartyType.Organization => (await organizations.GetOrganizationAsync(party.Id, cancellationToken))?.IsActive == true,
            _ => false,
        };
    }
}
