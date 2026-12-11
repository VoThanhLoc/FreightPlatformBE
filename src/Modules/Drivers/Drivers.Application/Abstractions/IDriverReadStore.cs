using Drivers.Application.Common;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Assignments;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;

namespace Drivers.Application.Abstractions;

/// <summary>Collection queries (no tracking). Every filter that scopes results to the caller is mandatory input.</summary>
public interface IDriverReadStore
{
    /// <summary>The caller's own profile and drivers with an open affiliation with one of <paramref name="filter"/>'s organizations.</summary>
    Task<PagedResult<Driver>> ListDriversAsync(DriverListFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>An organization's affiliations (all statuses: its history), newest first.</summary>
    Task<PagedResult<AffiliationRow>> ListAffiliationsAsync(Guid organizationId, AffiliationStatus? status, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Assignments visible to the caller (see <see cref="AssignmentListFilter"/>), newest first.</summary>
    Task<PagedResult<DriverVehicleAssignment>> ListAssignmentsAsync(AssignmentListFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Licence records waiting for platform verification, oldest submission first.</summary>
    Task<PagedResult<LicenseRow>> ListPendingLicensesAsync(PageRequest page, CancellationToken cancellationToken);
}

/// <param name="CallerUserId">The caller: their own profile is always included.</param>
/// <param name="OrganizationIds">Organizations whose affiliated drivers the caller may read.</param>
/// <param name="OrganizationFilter">Only drivers affiliated with this organization (must be one of <paramref name="OrganizationIds"/>).</param>
public sealed record DriverListFilter(Guid CallerUserId, IReadOnlyCollection<Guid> OrganizationIds, Guid? OrganizationFilter, DriverStatus? Status);

/// <param name="CallerUserId">Assignments of the caller's own driver profile, and those the caller made as an individual.</param>
/// <param name="OrganizationIds">Organizations whose assignments the caller may read.</param>
public sealed record AssignmentListFilter(
    Guid CallerUserId,
    IReadOnlyCollection<Guid> OrganizationIds,
    Guid? DriverId,
    Guid? VehicleId,
    Guid? OrganizationFilter,
    AssignmentStatus? Status,
    DateOnly Today);

public sealed record AffiliationRow(DriverAffiliation Affiliation, string DriverCode, Guid DriverUserId);

public sealed record LicenseRow(DriverLicense License, string DriverCode, Guid DriverUserId);
