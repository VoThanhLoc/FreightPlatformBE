using Vehicles.Application.Common;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Abstractions;

/// <summary>Read-only queries (no tracking) for listings across vehicles and audit history.</summary>
public interface IVehicleReadStore
{
    /// <summary>
    /// Vehicles managed by one of <paramref name="managingParties"/> (verified owner, or registering party until ownership is
    /// verified) or operated by one of <paramref name="operatingParties"/> under an agreement in effect on <c>query.Today</c>.
    /// </summary>
    Task<PagedResult<VehicleListItem>> ListVehiclesAsync(IReadOnlyCollection<PartyReference> managingParties, IReadOnlyCollection<PartyReference> operatingParties, VehicleListFilter filter, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Agreements granted by one of <paramref name="ownerParties"/> or held by one of <paramref name="operatorParties"/>, newest first.</summary>
    Task<PagedResult<AgreementListItem>> ListAgreementsAsync(IReadOnlyCollection<PartyReference> ownerParties, IReadOnlyCollection<PartyReference> operatorParties, AgreementStatus? status, DateOnly today, PageRequest page, CancellationToken cancellationToken);

    Task<PagedResult<PendingItem<VehicleOwnership>>> ListPendingOwnershipsAsync(PageRequest page, CancellationToken cancellationToken);

    /// <summary>Agreements pending verification, oldest submission first, with the vehicle facts needed for <c>CanTerminate</c>.</summary>
    Task<PagedResult<AgreementListItem>> ListPendingAgreementsAsync(PageRequest page, CancellationToken cancellationToken);

    Task<PagedResult<PendingItem<VehicleInspection>>> ListPendingInspectionsAsync(PageRequest page, CancellationToken cancellationToken);

    /// <summary>
    /// The audit entries of one agreement of one vehicle: its lifecycle actions (<c>AgreementHistory.Actions</c>) targeting
    /// <paramref name="agreementId"/>, oldest first (<c>OccurredAt</c>, then <c>Id</c>), filtered and paged in the database.
    /// The caller has already decided that the agreement belongs to the vehicle and may be read.
    /// </summary>
    Task<PagedResult<VehicleAuditEntry>> ListAgreementHistoryAsync(Guid vehicleId, Guid agreementId, PageRequest page, CancellationToken cancellationToken);
}

/// <param name="LicensePlate">Normalized plate prefix to search for, or null.</param>
public sealed record VehicleListFilter(DateOnly Today, VehicleStatus? Status = null, string? LicensePlate = null, Guid? VehicleTypeId = null, Guid? BodyTypeId = null);

/// <summary>A vehicle (no child records loaded) and whether the caller manages it (otherwise only operates it).</summary>
public sealed record VehicleListItem(Vehicle Vehicle, bool Managed);

/// <summary>
/// An agreement with its vehicle, projected in the same query: the vehicle's current <paramref name="ManagingParty"/> (as
/// <c>Vehicle.ManagingParty</c>) and whether it is decommissioned, so <c>CanTerminate</c> needs no query per row.
/// </summary>
public sealed record AgreementListItem(VehicleOperatingAgreement Agreement, string VehicleCode, string LicensePlate, PartyReference ManagingParty, bool VehicleDecommissioned);

/// <summary>A record waiting for a platform operator, with the vehicle it belongs to.</summary>
public sealed record PendingItem<T>(T Item, string VehicleCode, string LicensePlate);
