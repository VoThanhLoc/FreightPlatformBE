using Drivers.Application.Abstractions;
using Drivers.Application.Common;
using Drivers.Domain.Affiliations;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Documents;
using Drivers.Domain.Drivers;
using Drivers.Domain.LicenseClasses;
using Drivers.Domain.Licenses;
using Drivers.Domain.Reminders;

namespace Drivers.UnitTests.Support;

/// <summary>
/// In-memory stand-in for the Drivers persistence ports. Aggregates are kept by reference. SQL Server behaviour (unique
/// indexes, row versions, transactions) is covered by the opt-in SQL Server integration tests.
/// </summary>
internal sealed class InMemoryDriversStore :
    IDriverRepository, ILicenseClassCatalog, IDriverDocumentRepository, IAssignmentRepository, IConcurrencyLockRepository, ILicenseReminderRepository, IDriverAuditLog, IDriverReadStore, IDriversUnitOfWork
{
    private readonly Queue<SaveOutcome> _plannedOutcomes = new();

    public List<Driver> Drivers { get; } = [];

    public List<LicenseClass> LicenseClasses { get; } = [.. LicenseClassCatalog.All];

    public List<DriverDocument> Documents { get; } = [];

    public List<DriverVehicleAssignment> Assignments { get; } = [];

    public List<ConcurrencyLock> Locks { get; } = [];

    public List<LicenseExpiryReminder> Reminders { get; } = [];

    public List<DriverAuditEntry> AuditEntries { get; } = [];

    public int SaveCount { get; private set; }

    public void PlanSaveOutcome(SaveOutcome outcome) => _plannedOutcomes.Enqueue(outcome);

    public Task<Driver?> GetAggregateAsync(Guid driverId, CancellationToken cancellationToken) => Task.FromResult(Drivers.SingleOrDefault(d => d.Id == driverId));

    public Task<Driver?> GetAggregateByUserAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(Drivers.SingleOrDefault(d => d.UserId == userId));

    public Task<Driver?> GetAggregateByAffiliationAsync(Guid affiliationId, CancellationToken cancellationToken) =>
        Task.FromResult(Drivers.SingleOrDefault(d => d.Affiliations.Any(a => a.Id == affiliationId)));

    public Task<bool> LicenseNumberHeldByAnotherDriverAsync(string licenseNumber, Guid driverId, IReadOnlyCollection<LicenseStatus> statuses, CancellationToken cancellationToken) =>
        Task.FromResult(Drivers.Any(d => d.Id != driverId && d.Licenses.Any(l => statuses.Contains(l.Status) && l.LicenseNumber == licenseNumber)));

    public void Add(Driver driver) => Drivers.Add(driver);

    public Task<IReadOnlyList<LicenseClass>> GetAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LicenseClass>>(LicenseClasses);

    public Task<DriverDocument?> GetAsync(Guid driverId, Guid documentId, CancellationToken cancellationToken) =>
        Task.FromResult(Documents.SingleOrDefault(d => d.DriverId == driverId && d.Id == documentId));

    public Task<PagedResult<DriverDocument>> ListAsync(Guid driverId, IReadOnlyCollection<DriverDocumentType> types, DriverDocumentStatus? status, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Documents
            .Where(d => d.DriverId == driverId && types.Contains(d.DocumentType) && (status is null || d.Status == status))
            .OrderByDescending(d => d.CreatedAt).ToList().ToPaged(page));

    public void Add(DriverDocument document) => Documents.Add(document);

    public Task<DriverVehicleAssignment?> GetAsync(Guid assignmentId, CancellationToken cancellationToken) => Task.FromResult(Assignments.SingleOrDefault(a => a.Id == assignmentId));

    public Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DriverVehicleAssignment>>(Assignments.Where(a => a.DriverId == driverId && a.Status == AssignmentStatus.Active).ToList());

    public Task<IReadOnlyList<DriverVehicleAssignment>> ListActiveForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DriverVehicleAssignment>>(Assignments.Where(a => a.VehicleId == vehicleId && a.Status == AssignmentStatus.Active).ToList());

    public Task<ConcurrencyLock?> GetAsync(ConcurrencyLockScope scope, Guid scopeId, CancellationToken cancellationToken) =>
        Task.FromResult(Locks.SingleOrDefault(l => l.Scope == scope && l.ScopeId == scopeId));

    public void Add(ConcurrencyLock concurrencyLock) => Locks.Add(concurrencyLock);

    public void Add(DriverVehicleAssignment assignment) => Assignments.Add(assignment);

    public Task<IReadOnlyList<LicenseExpiryReminder>> ListPendingForDriverAsync(Guid driverId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LicenseExpiryReminder>>(Reminders.Where(r => r.DriverId == driverId && r.Status == ReminderStatus.Pending).ToList());

    public Task<bool> ExistsAsync(Guid licenseId, ReminderType reminderType, CancellationToken cancellationToken) =>
        Task.FromResult(Reminders.Any(r => r.LicenseId == licenseId && r.ReminderType == reminderType));

    public void Add(LicenseExpiryReminder reminder) => Reminders.Add(reminder);

    public void Add(DriverAuditEntry entry) => AuditEntries.Add(entry);

    public Task<PagedResult<Driver>> ListDriversAsync(DriverListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        bool AffiliatedWith(Driver d, Guid orgId) => d.OpenAffiliationWith(orgId) is not null;
        var visible = Drivers.Where(d =>
            (filter.OrganizationFilter is { } orgId
                ? AffiliatedWith(d, orgId)
                : d.UserId == filter.CallerUserId || filter.OrganizationIds.Any(o => AffiliatedWith(d, o)))
            && (filter.Status is null || d.Status == filter.Status));
        return Task.FromResult(visible.OrderBy(d => d.DriverCode).ToList().ToPaged(page));
    }

    public Task<PagedResult<AffiliationRow>> ListAffiliationsAsync(Guid organizationId, AffiliationStatus? status, PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Drivers
            .SelectMany(d => d.Affiliations.Select(a => new AffiliationRow(a, d.DriverCode, d.UserId)))
            .Where(r => r.Affiliation.OrganizationId == organizationId && (status is null || r.Affiliation.Status == status))
            .OrderByDescending(r => r.Affiliation.CreatedAt).ToList().ToPaged(page));

    public Task<PagedResult<DriverVehicleAssignment>> ListAssignmentsAsync(AssignmentListFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var ownDriverId = Drivers.SingleOrDefault(d => d.UserId == filter.CallerUserId)?.Id;
        var visible = Assignments.Where(a =>
            (filter.OrganizationFilter is { } orgId
                ? a.AssignedByPartyType == PartyType.Organization && a.AssignedByPartyId == orgId
                : a.DriverId == ownDriverId
                    || (a.AssignedByPartyType == PartyType.User && a.AssignedByPartyId == filter.CallerUserId)
                    || (a.AssignedByPartyType == PartyType.Organization && filter.OrganizationIds.Contains(a.AssignedByPartyId)))
            && (filter.DriverId is null || a.DriverId == filter.DriverId)
            && (filter.VehicleId is null || a.VehicleId == filter.VehicleId)
            && (filter.Status is null || a.StatusOn(filter.Today) == filter.Status));
        return Task.FromResult(visible.OrderByDescending(a => a.CreatedAt).ToList().ToPaged(page));
    }

    public Task<PagedResult<LicenseRow>> ListPendingLicensesAsync(PageRequest page, CancellationToken cancellationToken) =>
        Task.FromResult(Drivers
            .SelectMany(d => d.Licenses.Where(l => l.Status == LicenseStatus.PendingVerification).Select(l => new LicenseRow(l, d.DriverCode, d.UserId)))
            .OrderBy(r => r.License.SubmittedAt).ToList().ToPaged(page));

    public Task<SaveOutcome> SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.FromResult(_plannedOutcomes.TryDequeue(out var outcome) ? outcome : SaveOutcome.Saved);
    }
}
