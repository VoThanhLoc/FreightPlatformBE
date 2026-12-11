using Drivers.Application.Abstractions;
using Drivers.Application.Common;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Assignments;
using Drivers.Domain.Common;
using Drivers.Domain.Drivers;
using Drivers.Domain.Licenses;
using Microsoft.EntityFrameworkCore;

namespace Drivers.Infrastructure.Persistence.Repositories;

/// <summary>Collection queries without tracking. Every query is scoped by the caller data in its filter.</summary>
internal sealed class DriverReadStore(DriversDbContext context) : IDriverReadStore
{
    public Task<PagedResult<Driver>> ListDriversAsync(DriverListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var organizationIds = filter.OrganizationIds.ToList();
        var query = context.Drivers.AsNoTracking();
        if (filter.OrganizationFilter is { } organizationId)
        {
            query = query.Where(d => context.DriverAffiliations.Any(a => a.DriverId == d.Id && a.OrganizationId == organizationId && a.Status != AffiliationStatus.Terminated));
        }
        else
        {
            query = query.Where(d => d.UserId == filter.CallerUserId
                || context.DriverAffiliations.Any(a => a.DriverId == d.Id && organizationIds.Contains(a.OrganizationId) && a.Status != AffiliationStatus.Terminated));
        }

        if (filter.Status is { } status)
        {
            query = query.Where(d => d.Status == status);
        }

        return query.OrderBy(d => d.DriverCode).ToPagedAsync(page, cancellationToken);
    }

    public async Task<PagedResult<AffiliationRow>> ListAffiliationsAsync(Guid organizationId, AffiliationStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = context.DriverAffiliations.AsNoTracking().Where(a => a.OrganizationId == organizationId);
        if (status is { } statusFilter)
        {
            query = query.Where(a => a.Status == statusFilter);
        }

        var rows = await query
            .OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
            .Join(context.Drivers, a => a.DriverId, d => d.Id, (a, d) => new { Affiliation = a, d.DriverCode, d.UserId })
            .ToPagedAsync(page, cancellationToken);
        return rows.Map(r => new AffiliationRow(r.Affiliation, r.DriverCode, r.UserId));
    }

    public async Task<PagedResult<DriverVehicleAssignment>> ListAssignmentsAsync(AssignmentListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var ownDriverId = await context.Drivers.Where(d => d.UserId == filter.CallerUserId).Select(d => (Guid?)d.Id).SingleOrDefaultAsync(cancellationToken);
        var organizationIds = filter.OrganizationIds.ToList();
        var callerUserId = filter.CallerUserId;
        var query = context.DriverVehicleAssignments.AsNoTracking();
        if (filter.OrganizationFilter is { } organizationId)
        {
            query = query.Where(a => a.AssignedByPartyType == PartyType.Organization && a.AssignedByPartyId == organizationId);
        }
        else
        {
            query = query.Where(a => a.DriverId == ownDriverId
                || (a.AssignedByPartyType == PartyType.User && a.AssignedByPartyId == callerUserId)
                || (a.AssignedByPartyType == PartyType.Organization && organizationIds.Contains(a.AssignedByPartyId)));
        }

        if (filter.DriverId is { } driverId)
        {
            query = query.Where(a => a.DriverId == driverId);
        }

        if (filter.VehicleId is { } vehicleId)
        {
            query = query.Where(a => a.VehicleId == vehicleId);
        }

        var today = filter.Today;
        query = filter.Status switch
        {
            AssignmentStatus.Active => query.Where(a => a.Status == AssignmentStatus.Active && (a.EndDate == null || a.EndDate >= today)),
            AssignmentStatus.Ended => query.Where(a => a.Status == AssignmentStatus.Ended || (a.Status == AssignmentStatus.Active && a.EndDate < today)),
            AssignmentStatus.Cancelled => query.Where(a => a.Status == AssignmentStatus.Cancelled),
            _ => query,
        };

        return await query.OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id).ToPagedAsync(page, cancellationToken);
    }

    public async Task<PagedResult<LicenseRow>> ListPendingLicensesAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var rows = await context.DriverLicenses.AsNoTracking()
            .Where(l => l.Status == LicenseStatus.PendingVerification)
            .OrderBy(l => l.SubmittedAt).ThenBy(l => l.Id)
            .Join(context.Drivers, l => l.DriverId, d => d.Id, (l, d) => new { License = l, d.DriverCode, d.UserId })
            .ToPagedAsync(page, cancellationToken);
        return rows.Map(r => new LicenseRow(r.License, r.DriverCode, r.UserId));
    }
}
