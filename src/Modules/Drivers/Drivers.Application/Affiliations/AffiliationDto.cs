using Drivers.Domain.Affiliations;
using Drivers.Domain.Common;

namespace Drivers.Application.Affiliations;

/// <summary>A driver's affiliation with an organization. <see cref="DriverFullName"/> comes from Identity.</summary>
public sealed record AffiliationDto(
    Guid Id,
    Guid DriverId,
    string DriverCode,
    Guid DriverUserId,
    string? DriverFullName,
    Guid OrganizationId,
    string AffiliationType,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    string? StatusReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static AffiliationDto From(DriverAffiliation affiliation, string driverCode, Guid driverUserId, string? driverFullName)
    {
        ArgumentNullException.ThrowIfNull(affiliation);
        return new AffiliationDto(
            affiliation.Id, affiliation.DriverId, driverCode, driverUserId, driverFullName, affiliation.OrganizationId, EnumCode.ToCode(affiliation.AffiliationType),
            affiliation.StartDate, affiliation.EndDate, EnumCode.ToCode(affiliation.Status), affiliation.StatusReason, affiliation.CreatedAt, affiliation.UpdatedAt);
    }
}
