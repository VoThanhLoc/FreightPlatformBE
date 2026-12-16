using Vehicles.Application.Abstractions;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Reminders;
using Vehicles.Domain.Vehicles;

namespace Vehicles.UnitTests.Support;

/// <summary>
/// In-memory stand-in for the Vehicles persistence ports. Aggregates are kept by reference. SQL Server behaviour (unique
/// indexes, row versions, transactions) is covered by the opt-in SQL Server integration tests.
/// </summary>
internal sealed class InMemoryVehiclesStore :
    IVehicleRepository, IVehicleMasterData, IVehicleDocumentRepository, IInspectionReminderRepository, IVehicleAuditLog, IVehicleReadStore, IVehiclesUnitOfWork
{
    private readonly Queue<SaveOutcome> _plannedOutcomes = new();

    public List<Vehicle> Vehicles { get; } = [];

    public List<VehicleDocument> Documents { get; } = [];

    public List<InspectionExpiryReminder> Reminders { get; } = [];

    public List<VehicleAuditEntry> AuditEntries { get; } = [];

    public List<VehicleType> VehicleTypes { get; } = [VehicleBuilder.Truck, VehicleBuilder.Tractor, VehicleBuilder.Van];

    public List<VehicleBodyType> BodyTypes { get; } = [VehicleBuilder.Box, VehicleBuilder.Flatbed, VehicleBuilder.RetiredBody];

    public int SaveCount { get; private set; }

    public void PlanSaveOutcome(SaveOutcome outcome) => _plannedOutcomes.Enqueue(outcome);

    public Task<Vehicle?> GetAggregateAsync(Guid vehicleId, CancellationToken cancellationToken) => Task.FromResult(Vehicles.SingleOrDefault(v => v.Id == vehicleId));

    public Task<bool> LicensePlateInUseAsync(string licensePlate, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles.Any(v => v.LicensePlate == licensePlate && v.Status != VehicleStatus.Decommissioned));

    public void Add(Vehicle vehicle) => Vehicles.Add(vehicle);

    public Task<(IReadOnlyList<VehicleType> VehicleTypes, IReadOnlyList<VehicleBodyType> BodyTypes)> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<VehicleType>, IReadOnlyList<VehicleBodyType>)>((VehicleTypes, BodyTypes));

    public Task<VehicleDocument?> GetAsync(Guid vehicleId, Guid documentId, CancellationToken cancellationToken) =>
        Task.FromResult(Documents.SingleOrDefault(d => d.VehicleId == vehicleId && d.Id == documentId));

    public Task<PagedResult<VehicleDocument>> ListAsync(Guid vehicleId, IReadOnlyCollection<VehicleDocumentType>? types, VehicleDocumentStatus? status, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Documents
            .Where(d => d.VehicleId == vehicleId && (types is null || types.Contains(d.DocumentType)) && (status is null || d.Status == status))
            .OrderByDescending(d => d.CreatedAt)
            .ToList()
            .ToPaged(page));

    public void Add(VehicleDocument document) => Documents.Add(document);

    public Task<IReadOnlyList<InspectionExpiryReminder>> ListPendingForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InspectionExpiryReminder>>(Reminders.Where(r => r.VehicleId == vehicleId && r.Status == ReminderStatus.Pending).ToList());

    public Task<bool> ExistsAsync(Guid inspectionId, ReminderType reminderType, CancellationToken cancellationToken) =>
        Task.FromResult(Reminders.Any(r => r.InspectionId == inspectionId && r.ReminderType == reminderType));

    public void Add(InspectionExpiryReminder reminder) => Reminders.Add(reminder);

    public void Add(VehicleAuditEntry entry) => AuditEntries.Add(entry);

    public Task<PagedResult<VehicleListItem>> ListVehiclesAsync(IReadOnlyCollection<PartyReference> managingParties, IReadOnlyCollection<PartyReference> operatingParties, VehicleListFilter filter, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles
            .Select(v => (Vehicle: v, Managed: managingParties.Contains(v.ManagingParty), Operated: v.AuthorizedAgreementsOn(filter.Today).Any(a => operatingParties.Contains(a.Operator))))
            .Where(x => (x.Managed || x.Operated)
                && (filter.Status is null || x.Vehicle.Status == filter.Status)
                && (filter.LicensePlate is null || x.Vehicle.LicensePlate.StartsWith(filter.LicensePlate, StringComparison.Ordinal))
                && (filter.VehicleTypeId is null || x.Vehicle.VehicleTypeId == filter.VehicleTypeId)
                && (filter.BodyTypeId is null || x.Vehicle.VehicleBodyTypeId == filter.BodyTypeId))
            .OrderBy(x => x.Vehicle.LicensePlate, StringComparer.Ordinal)
            .Select(x => new VehicleListItem(x.Vehicle, x.Managed))
            .ToList()
            .ToPaged(page));

    public Task<PagedResult<AgreementListItem>> ListAgreementsAsync(IReadOnlyCollection<PartyReference> ownerParties, IReadOnlyCollection<PartyReference> operatorParties, AgreementStatus? status, DateOnly today, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles
            .SelectMany(v => v.OperatingAgreements.Select(a => new AgreementListItem(a, v.VehicleCode, v.LicensePlate, v.ManagingParty, v.IsDecommissioned)))
            .Where(x => (ownerParties.Contains(x.Agreement.Owner) || operatorParties.Contains(x.Agreement.Operator)) && (status is null || x.Agreement.StatusOn(today) == status))
            .OrderByDescending(x => x.Agreement.CreatedAt)
            .ToList()
            .ToPaged(page));

    public Task<PagedResult<PendingItem<VehicleOwnership>>> ListPendingOwnershipsAsync(PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles.SelectMany(v => v.Ownerships.Where(o => o.Status == OwnershipStatus.PendingVerification).Select(o => new PendingItem<VehicleOwnership>(o, v.VehicleCode, v.LicensePlate))).ToList().ToPaged(page));

    public Task<PagedResult<AgreementListItem>> ListPendingAgreementsAsync(PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles.SelectMany(v => v.OperatingAgreements.Where(a => a.Status == AgreementStatus.PendingVerification).Select(a => new AgreementListItem(a, v.VehicleCode, v.LicensePlate, v.ManagingParty, v.IsDecommissioned))).ToList().ToPaged(page));

    public Task<PagedResult<PendingItem<VehicleInspection>>> ListPendingInspectionsAsync(PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Vehicles.SelectMany(v => v.Inspections.Where(i => i.VerificationStatus == InspectionVerificationStatus.PendingVerification).Select(i => new PendingItem<VehicleInspection>(i, v.VehicleCode, v.LicensePlate))).ToList().ToPaged(page));

    public Task<PagedResult<VehicleAuditEntry>> ListAgreementHistoryAsync(Guid vehicleId, Guid agreementId, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(AuditEntries
            .Where(e => e.VehicleId == vehicleId && e.TargetResourceId == agreementId && AgreementHistory.Actions.Contains(e.Action))
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .ToList()
            .ToPaged(page));

    public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.FromResult(_plannedOutcomes.Count > 0 ? _plannedOutcomes.Dequeue() : SaveOutcome.Saved);
    }
}
