namespace Vehicles.Domain.Inspections;

/// <summary>The inspection's result as stated on the record. Codes: <c>PASSED</c>, <c>FAILED</c>.</summary>
public enum InspectionStatus
{
    /// <summary>Passed: the record carries a validity period.</summary>
    Passed = 1,

    /// <summary>Failed: no validity period. A failed result that is the latest approved inspection leaves the vehicle without a valid inspection.</summary>
    Failed = 2,
}
