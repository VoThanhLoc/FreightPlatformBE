using Microsoft.EntityFrameworkCore;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Common;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Ownerships;

namespace Vehicles.Infrastructure.Persistence.Repositories;

/// <summary>Cross-vehicle listings, no tracking. Party filters mirror <c>Vehicle.ManagingParty</c> and <c>AgreementsInEffectOn</c>.</summary>
internal sealed class VehicleReadStore(VehiclesDbContext context) : IVehicleReadStore
{
    public Task<PagedResult<VehicleListItem>> ListVehiclesAsync(IReadOnlyCollection<PartyReference> managingParties, IReadOnlyCollection<PartyReference> operatingParties, VehicleListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var managers = PartyIds.Of(managingParties);
        var operators = PartyIds.Of(operatingParties);
        if (managers.IsEmpty && operators.IsEmpty)
        {
            return Task.FromResult(new PagedResult<VehicleListItem>([], page.Page, page.PageSize, 0));
        }

        var today = filter.Today;
        var ownerships = context.VehicleOwnerships;
        var agreements = context.VehicleOperatingAgreements;

        var query = context.Vehicles.AsNoTracking()
            .Select(v => new
            {
                Vehicle = v,

                // Managing party: the verified owner, or the registering party while ownership is unverified.
                Managed = ownerships.Any(o => o.VehicleId == v.Id && o.Status == OwnershipStatus.Verified
                              && (managers.UserIds.Contains(o.OwnerUserId) || managers.OrganizationIds.Contains(o.OwnerOrganizationId)))
                          || (!ownerships.Any(o => o.VehicleId == v.Id && o.Status == OwnershipStatus.Verified)
                              && ownerships.Any(o => o.VehicleId == v.Id && o.ClaimType == OwnershipClaimType.Registration
                                  && (managers.UserIds.Contains(o.OwnerUserId) || managers.OrganizationIds.Contains(o.OwnerOrganizationId)))),
                // Operated: an agreement in effect, held by one of the parties and granted by the current verified owner
                // (mirrors Vehicle.AuthorizedAgreementsOn; a previous owner's agreement authorizes nothing).
                Operated = agreements.Any(a => a.VehicleId == v.Id && a.Status == AgreementStatus.Active && a.StartDate <= today && (a.EndDate == null || a.EndDate >= today)
                    && (operators.UserIds.Contains(a.OperatorUserId) || operators.OrganizationIds.Contains(a.OperatorOrganizationId))
                    && ownerships.Any(o => o.VehicleId == v.Id && o.Status == OwnershipStatus.Verified && o.OwnerType == a.OwnerType
                        && o.OwnerUserId == a.OwnerUserId && o.OwnerOrganizationId == a.OwnerOrganizationId)),
            })
            .Where(x => x.Managed || x.Operated);

        if (filter.Status is { } status)
        {
            query = query.Where(x => x.Vehicle.Status == status);
        }

        if (filter.LicensePlate is { } plate)
        {
            query = query.Where(x => x.Vehicle.LicensePlate.StartsWith(plate));
        }

        if (filter.VehicleTypeId is { } typeId)
        {
            query = query.Where(x => x.Vehicle.VehicleTypeId == typeId);
        }

        if (filter.BodyTypeId is { } bodyId)
        {
            query = query.Where(x => x.Vehicle.VehicleBodyTypeId == bodyId);
        }

        return MapAsync(
            query.OrderBy(x => x.Vehicle.LicensePlate).ThenBy(x => x.Vehicle.Id).ToPagedAsync(page, cancellationToken),
            x => new VehicleListItem(x.Vehicle, x.Managed));
    }

    public Task<PagedResult<AgreementListItem>> ListAgreementsAsync(IReadOnlyCollection<PartyReference> ownerParties, IReadOnlyCollection<PartyReference> operatorParties, AgreementStatus? status, DateOnly today, PageRequest page, CancellationToken cancellationToken)
    {
        var owners = PartyIds.Of(ownerParties);
        var operators = PartyIds.Of(operatorParties);
        if (owners.IsEmpty && operators.IsEmpty)
        {
            return Task.FromResult(new PagedResult<AgreementListItem>([], page.Page, page.PageSize, 0));
        }

        var agreements = context.VehicleOperatingAgreements.AsNoTracking()
            .Where(a => owners.UserIds.Contains(a.OwnerUserId) || owners.OrganizationIds.Contains(a.OwnerOrganizationId)
                || operators.UserIds.Contains(a.OperatorUserId) || operators.OrganizationIds.Contains(a.OperatorOrganizationId));

        // Status as of today (StatusOn): an active agreement past its end date is reported as expired.
        agreements = status switch
        {
            null => agreements,
            AgreementStatus.Active => agreements.Where(a => a.Status == AgreementStatus.Active && (a.EndDate == null || a.EndDate >= today)),
            AgreementStatus.Expired => agreements.Where(a => a.Status == AgreementStatus.Expired || (a.Status == AgreementStatus.Active && a.EndDate < today)),
            { } other => agreements.Where(a => a.Status == other),
        };

        var query = from a in agreements
                    join v in context.Vehicles on a.VehicleId equals v.Id
                    orderby a.CreatedAt descending, a.Id
                    select new { Agreement = a, v.VehicleCode, v.LicensePlate };
        return MapAsync(query.ToPagedAsync(page, cancellationToken), x => new AgreementListItem(x.Agreement, x.VehicleCode, x.LicensePlate));
    }

    public Task<PagedResult<PendingItem<VehicleOwnership>>> ListPendingOwnershipsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = from o in context.VehicleOwnerships.AsNoTracking()
                    where o.Status == OwnershipStatus.PendingVerification
                    join v in context.Vehicles on o.VehicleId equals v.Id
                    orderby o.CreatedAt, o.Id
                    select new { Item = o, v.VehicleCode, v.LicensePlate };
        return MapAsync(query.ToPagedAsync(page, cancellationToken), x => new PendingItem<VehicleOwnership>(x.Item, x.VehicleCode, x.LicensePlate));
    }

    public Task<PagedResult<PendingItem<VehicleOperatingAgreement>>> ListPendingAgreementsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = from a in context.VehicleOperatingAgreements.AsNoTracking()
                    where a.Status == AgreementStatus.PendingVerification
                    join v in context.Vehicles on a.VehicleId equals v.Id
                    orderby a.SubmittedAt, a.Id
                    select new { Item = a, v.VehicleCode, v.LicensePlate };
        return MapAsync(query.ToPagedAsync(page, cancellationToken), x => new PendingItem<VehicleOperatingAgreement>(x.Item, x.VehicleCode, x.LicensePlate));
    }

    public Task<PagedResult<PendingItem<VehicleInspection>>> ListPendingInspectionsAsync(PageRequest page, CancellationToken cancellationToken)
    {
        var query = from i in context.VehicleInspections.AsNoTracking()
                    where i.VerificationStatus == InspectionVerificationStatus.PendingVerification
                    join v in context.Vehicles on i.VehicleId equals v.Id
                    orderby i.SubmittedAt, i.Id
                    select new { Item = i, v.VehicleCode, v.LicensePlate };
        return MapAsync(query.ToPagedAsync(page, cancellationToken), x => new PendingItem<VehicleInspection>(x.Item, x.VehicleCode, x.LicensePlate));
    }

    private static async Task<PagedResult<TOut>> MapAsync<TIn, TOut>(Task<PagedResult<TIn>> paged, Func<TIn, TOut> map) => (await paged).Map(map);
}
