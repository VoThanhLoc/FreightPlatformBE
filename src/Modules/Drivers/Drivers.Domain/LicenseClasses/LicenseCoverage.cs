namespace Drivers.Domain.LicenseClasses;

public enum LicenseCoverage
{
    Covered = 1,
    WeightNotCovered = 2,
    TrailerNotCovered = 3,
    /// <summary>The vehicle tows a trailer whose weight is not recorded, and the class limits trailer weight.</summary>
    TrailerWeightUnknown = 4,
}
