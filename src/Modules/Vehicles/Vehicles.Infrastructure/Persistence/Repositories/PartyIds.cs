using Vehicles.Domain.Common;

namespace Vehicles.Infrastructure.Persistence.Repositories;

/// <summary>A set of parties split into the user ids and organization ids SQL can compare with the party columns.</summary>
internal sealed record PartyIds(List<Guid?> UserIds, List<Guid?> OrganizationIds)
{
    public static PartyIds Of(IReadOnlyCollection<PartyReference> parties) =>
        new(
            parties.Where(p => p.Type == PartyType.User).Select(p => (Guid?)p.Id).Distinct().ToList(),
            parties.Where(p => p.Type == PartyType.Organization).Select(p => (Guid?)p.Id).Distinct().ToList());

    public bool IsEmpty => UserIds.Count == 0 && OrganizationIds.Count == 0;
}
