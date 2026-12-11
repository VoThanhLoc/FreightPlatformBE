namespace Drivers.Domain.Common;

/// <summary>Who makes an assignment: an individual (Identity user) or an organization. Codes <c>USER</c>, <c>ORGANIZATION</c>.</summary>
public enum PartyType
{
    User = 1,
    Organization = 2,
}
