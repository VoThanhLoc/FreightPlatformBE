namespace Vehicles.Domain.Vehicles;

/// <summary>
/// Vehicle record lifecycle: <c>Active ⇄ Inactive</c>, and <c>Active | Inactive → Decommissioned</c> (terminal).
/// <see cref="Active"/> only means the record is in service: whether the vehicle may actually be used is decided by the
/// eligibility policy (verified ownership, operating agreement, valid inspection, specification).
/// </summary>
public enum VehicleStatus
{
    Active = 1,

    /// <summary>Temporarily out of service (maintenance, seasonal). Still owned, agreements and inspections are kept.</summary>
    Inactive = 2,

    /// <summary>Permanently withdrawn (scrapped, sold off-platform). Terminal; frees the licence plate for a new record.</summary>
    Decommissioned = 3,
}
