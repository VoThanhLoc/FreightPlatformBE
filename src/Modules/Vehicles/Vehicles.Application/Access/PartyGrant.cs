using Vehicles.Domain.Common;

namespace Vehicles.Application.Access;

/// <summary>A party the caller may act for, with the Vehicles permissions the caller holds there.</summary>
/// <param name="IsActive">False for a suspended or closed organization: its vehicles can be read but not changed.</param>
public sealed record PartyGrant(PartyReference Party, IReadOnlySet<string> Permissions, bool IsActive)
{
    public bool Can(string permission) => Permissions.Contains(permission);
}
