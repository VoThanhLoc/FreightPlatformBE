using BuildingBlocks.Domain;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Ownerships;

namespace Vehicles.Domain.Vehicles;

/// <summary>
/// A vehicle with its ownership history, operating agreements and inspection history. The aggregate protects the rules
/// that span those records:
/// <list type="bullet">
/// <item>Ownership is separate from the vehicle record: at most one verified owner and at most one pending claim at a time;
/// a transfer ends the previous verified ownership the day before the new one starts, so verified periods never overlap.</item>
/// <item>Until ownership is verified, every claim is filed for the party that registered the vehicle (its managing party);
/// a different party can only become owner through a transfer requested by the verified owner.</item>
/// <item>Operating agreements are granted by the verified owner; agreements in effect on the same day must have compatible
/// rights (<see cref="AgreementRights"/>).</item>
/// <item>Inspections are history; the current inspection is the latest approved one.</item>
/// <item>A decommissioned vehicle accepts no changes.</item>
/// </list>
/// The vehicle stores no driver and no owner column: who owns it is the verified <see cref="VehicleOwnership"/>, who
/// operates it is an active <see cref="VehicleOperatingAgreement"/>. Concurrency: the vehicle row is versioned on every
/// change of the aggregate (including its child records), so two concurrent changes cannot both commit.
/// </summary>
public sealed class Vehicle : AggregateRoot<Guid>
{
    public const string CodePrefix = "VEH-";

    // The refusals operating agreement verification can fail with (codes and messages are part of the API); also used by
    // the other changes that share these checks.
    private static readonly AgreementVerificationBlocker DecommissionedBlocker = new("Vehicle.Decommissioned", "The vehicle is decommissioned and cannot be changed.");
    private static readonly AgreementVerificationBlocker NotPendingBlocker = new("Agreement.NotPending", "Only an agreement pending verification can be verified or rejected.");
    private static readonly AgreementVerificationBlocker OwnerChangedBlocker = new("Agreement.OwnerChanged", "The vehicle's verified owner is no longer the party that granted this agreement.");
    private static readonly AgreementVerificationBlocker AlreadyEndedBlocker = new("Agreement.AlreadyEnded", "The agreement's end date has passed.");
    private static readonly AgreementVerificationBlocker ConflictBlocker = new("Agreement.Conflict", "An active agreement already grants incompatible operating rights for an overlapping period.");

    private readonly List<VehicleOwnership> _ownerships = [];
    private readonly List<VehicleOperatingAgreement> _operatingAgreements = [];
    private readonly List<VehicleInspection> _inspections = [];

    // Also used by EF Core when materializing; the remaining properties are set from the database.
    private Vehicle(Guid id, string vehicleCode, string licensePlate, Guid registeredByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleCode = vehicleCode;
        LicensePlate = licensePlate;
        RegisteredByUserId = registeredByUserId;
        Status = VehicleStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    /// <summary>Server-generated, unique, human-readable code, for example <c>VEH-3F9A0C12B7E4</c>.</summary>
    public string VehicleCode { get; private set; }

    /// <summary>Normalized licence plate (<see cref="LicensePlateFormat"/>); unique among vehicles that are not decommissioned.</summary>
    public string LicensePlate { get; private set; }

    public Guid VehicleTypeId { get; private set; }

    public Guid? VehicleBodyTypeId { get; private set; }

    public string? Manufacturer { get; private set; }

    public string? Model { get; private set; }

    public int? ManufactureYear { get; private set; }

    public string? Color { get; private set; }

    public decimal DesignGrossWeight { get; private set; }

    public decimal PayloadCapacity { get; private set; }

    public decimal Length { get; private set; }

    public decimal Width { get; private set; }

    public decimal Height { get; private set; }

    public decimal? Volume { get; private set; }

    public bool HasTrailer { get; private set; }

    public TrailerType? TrailerType { get; private set; }

    public decimal? TrailerGrossWeight { get; private set; }

    public TransmissionType? TransmissionType { get; private set; }

    public SpecialVehicleType? SpecialVehicleType { get; private set; }

    public VehicleStatus Status { get; private set; }

    /// <summary>The user who registered the vehicle record (audit only; grants nothing).</summary>
    public Guid RegisteredByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<VehicleOwnership> Ownerships => _ownerships.AsReadOnly();

    public IReadOnlyCollection<VehicleOperatingAgreement> OperatingAgreements => _operatingAgreements.AsReadOnly();

    public IReadOnlyCollection<VehicleInspection> Inspections => _inspections.AsReadOnly();

    /// <summary>The current verified ownership, or null when ownership has never been verified.</summary>
    public VehicleOwnership? VerifiedOwnership => _ownerships.SingleOrDefault(o => o.Status == OwnershipStatus.Verified);

    public VehicleOwnership? PendingOwnershipClaim => _ownerships.SingleOrDefault(o => o.Status == OwnershipStatus.PendingVerification);

    /// <summary>
    /// The party that manages the vehicle record: the verified owner, or, until ownership is verified, the party that
    /// registered it (every registration claim is for that same party).
    /// </summary>
    public PartyReference ManagingParty =>
        VerifiedOwnership?.Owner
        ?? _ownerships.Where(o => o.ClaimType == OwnershipClaimType.Registration).OrderBy(o => o.CreatedAt).First().Owner;

    /// <summary>The latest approved inspection (by inspection date), valid or not; null when none is approved.</summary>
    public VehicleInspection? CurrentInspection =>
        _inspections.Where(i => i.IsApproved).OrderByDescending(i => i.InspectedAt).ThenByDescending(i => i.CreatedAt).FirstOrDefault();

    public bool IsDecommissioned => Status == VehicleStatus.Decommissioned;

    /// <summary>Generates the code from the id's random part (unique index; a collision is reported as a conflict).</summary>
    public static string CodeFor(Guid id) => CodePrefix + id.ToString("N")[^12..].ToUpperInvariant();

    /// <summary>
    /// Registers a vehicle together with the registering party's ownership claim (pending verification), so a vehicle
    /// never exists without an ownership record and nobody becomes owner without review.
    /// </summary>
    public static Vehicle Register(string licensePlate, VehicleClassification classification, VehicleSpecification specification, PartyReference claimant, DateOnly ownershipStartDate, Guid registeredByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(classification);
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(claimant);
        var plate = LicensePlateFormat.Normalize(licensePlate)
            ?? throw new DomainException("Vehicle.LicensePlateInvalid", "The licence plate is not valid.");
        if (registeredByUserId == Guid.Empty)
        {
            throw new DomainException("Vehicle.RegistrantRequired", "A vehicle needs the user who registers it.");
        }

        EnsureNotInFuture(ownershipStartDate, now);

        var id = Guid.CreateVersion7();
        var vehicle = new Vehicle(id, CodeFor(id), plate, registeredByUserId, now);
        vehicle.Apply(classification, specification);
        vehicle._ownerships.Add(VehicleOwnership.Claim(id, claimant, OwnershipClaimType.Registration, ownershipStartDate, null, registeredByUserId, now));
        return vehicle;
    }

    public void UpdateSpecification(VehicleClassification classification, VehicleSpecification specification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(classification);
        ArgumentNullException.ThrowIfNull(specification);
        BeginChange(now);
        Apply(classification, specification);
        UpdatedAt = now;
    }

    /// <summary>
    /// <c>Active ⇄ Inactive</c>; either to <c>Decommissioned</c> (terminal), which also cancels a pending ownership claim and
    /// terminates draft, pending and active operating agreements. Active agreements already past their end date are
    /// persisted as expired first (<see cref="BeginChange"/>), not terminated. Verified ownership and inspections stay as
    /// history.
    /// </summary>
    /// <returns>The agreements this change terminated (empty unless decommissioning), so the caller can audit each one.</returns>
    public IReadOnlyList<VehicleOperatingAgreement> ChangeStatus(VehicleStatus target, Guid actorUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(target))
        {
            throw new DomainException("Vehicle.StatusInvalid", "The vehicle status is not valid.");
        }

        BeginChange(now);
        if (target == Status)
        {
            throw new DomainException("Vehicle.StatusUnchanged", "The vehicle already has this status.");
        }

        var terminated = new List<VehicleOperatingAgreement>();
        if (target == VehicleStatus.Decommissioned)
        {
            PendingOwnershipClaim?.Cancel(now);
            foreach (var agreement in _operatingAgreements.Where(a => a.StatusOn(Text.UtcDate(now)) is AgreementStatus.Draft or AgreementStatus.PendingVerification or AgreementStatus.Active).ToList())
            {
                agreement.Terminate(actorUserId, "Vehicle decommissioned.", now);
                terminated.Add(agreement);
            }
        }

        Status = target;
        UpdatedAt = now;
        return terminated;
    }

    /// <summary>A new registration claim by the managing party, when the vehicle has no verified owner and no pending claim (for example after a rejection).</summary>
    public VehicleOwnership ClaimOwnership(PartyReference owner, DateOnly startDate, Guid? supportingDocumentId, Guid requestedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);
        BeginChange(now);
        if (VerifiedOwnership is not null)
        {
            throw new DomainException("Ownership.AlreadyVerified", "The vehicle already has a verified owner. Ownership can only change by a transfer.");
        }

        EnsureNoPendingClaim();
        if (owner != ManagingParty)
        {
            throw new DomainException("Ownership.ClaimantMismatch", "Until ownership is verified, only the party that registered the vehicle can claim it.");
        }

        EnsureNotInFuture(startDate, now);
        return AddClaim(owner, OwnershipClaimType.Registration, startDate, supportingDocumentId, requestedByUserId, now);
    }

    /// <summary>The verified owner requests a transfer to <paramref name="newOwner"/>; it takes effect only once verified.</summary>
    public VehicleOwnership RequestOwnershipTransfer(PartyReference newOwner, DateOnly transferDate, Guid? supportingDocumentId, Guid requestedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(newOwner);
        BeginChange(now);
        var current = VerifiedOwnership
            ?? throw new DomainException("Ownership.NotVerified", "Only a vehicle with a verified owner can be transferred.");
        EnsureNoPendingClaim();
        if (newOwner == current.Owner)
        {
            throw new DomainException("Ownership.TransferToSameOwner", "The vehicle already belongs to this owner.");
        }

        if (transferDate <= current.OwnershipStartDate)
        {
            throw new DomainException("Ownership.PeriodsOverlap", "The transfer must take effect after the current ownership started.");
        }

        EnsureNotInFuture(transferDate, now);
        return AddClaim(newOwner, OwnershipClaimType.Transfer, transferDate, supportingDocumentId, requestedByUserId, now);
    }

    public void WithdrawOwnershipClaim(Guid ownershipId, DateTimeOffset now)
    {
        BeginChange(now);
        FindOwnership(ownershipId).Cancel(now);
        UpdatedAt = now;
    }

    /// <summary>A platform operator verifies a pending claim. A verified transfer ends the previous ownership the day before.</summary>
    public VehicleOwnership VerifyOwnership(Guid ownershipId, Guid verifiedByUserId, DateTimeOffset now)
    {
        BeginChange(now);
        var claim = FindOwnership(ownershipId);
        if (claim.Status != OwnershipStatus.PendingVerification)
        {
            throw new DomainException("Ownership.NotPending", "Only a pending ownership claim can be verified, rejected or withdrawn.");
        }

        if (VerifiedOwnership is { } current)
        {
            if (claim.ClaimType != OwnershipClaimType.Transfer)
            {
                throw new DomainException("Ownership.AlreadyVerified", "The vehicle already has a verified owner.");
            }

            current.End(claim.OwnershipStartDate.AddDays(-1), now);
        }
        else if (claim.ClaimType == OwnershipClaimType.Transfer)
        {
            throw new DomainException("Ownership.NotVerified", "A transfer can only be verified while the vehicle has a verified owner.");
        }

        claim.Verify(verifiedByUserId, now);
        UpdatedAt = now;
        return claim;
    }

    public VehicleOwnership RejectOwnership(Guid ownershipId, Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        BeginChange(now);
        var claim = FindOwnership(ownershipId);
        claim.Reject(verifiedByUserId, reason, now);
        UpdatedAt = now;
        return claim;
    }

    /// <summary>
    /// The verified owner grants <paramref name="operatorParty"/> an operating right. Created as a draft; it takes effect
    /// only after submission and a platform operator's verification.
    /// </summary>
    public VehicleOperatingAgreement CreateOperatingAgreement(PartyReference operatorParty, AgreementType type, DateOnly startDate, DateOnly? endDate, Guid? agreementDocumentId, Guid createdByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(operatorParty);
        BeginChange(now);
        if (!Enum.IsDefined(type))
        {
            throw new DomainException("Agreement.TypeInvalid", "The agreement type is not valid.");
        }

        var ownership = VerifiedOwnership
            ?? throw new DomainException("Agreement.OwnershipNotVerified", "Operating agreements can only be granted by a verified owner.");
        if (type == AgreementType.OwnerOperated ? operatorParty != ownership.Owner : operatorParty == ownership.Owner)
        {
            throw new DomainException(
                "Agreement.OperatorInvalid",
                type == AgreementType.OwnerOperated ? "An owner-operated agreement must name the owner as operator." : "Use an owner-operated agreement when the owner operates the vehicle.");
        }

        if (endDate is { } end && end < startDate)
        {
            throw new DomainException("Agreement.DatesInvalid", "The end date cannot be before the start date.");
        }

        if (startDate < ownership.OwnershipStartDate)
        {
            throw new DomainException("Agreement.StartsBeforeOwnership", "An agreement cannot start before the owner's ownership started.");
        }

        var agreement = VehicleOperatingAgreement.Create(Id, ownership.Owner, operatorParty, type, startDate, endDate, agreementDocumentId, createdByUserId, now);
        _operatingAgreements.Add(agreement);
        UpdatedAt = now;
        return agreement;
    }

    public VehicleOperatingAgreement SubmitOperatingAgreement(Guid agreementId, DateTimeOffset now)
    {
        BeginChange(now);
        var agreement = FindAgreement(agreementId);

        // A draft granted by a previous owner never reaches the verification queue (verification would refuse it anyway).
        EnsureOwnerUnchanged(agreement);
        EnsureNotEnded(agreement, now);
        EnsureNoConflict(agreement, now);
        agreement.Submit(now);
        UpdatedAt = now;
        return agreement;
    }

    /// <summary>A platform operator activates a pending agreement, after re-checking ownership and conflicting rights.</summary>
    public VehicleOperatingAgreement VerifyOperatingAgreement(Guid agreementId, Guid verifiedByUserId, DateTimeOffset now)
    {
        BeginChange(now);
        var agreement = FindAgreement(agreementId);
        if (!IsPendingVerification(agreement))
        {
            throw Refusal(NotPendingBlocker);
        }

        EnsureOwnerUnchanged(agreement);
        EnsureNotEnded(agreement, now);
        EnsureNoConflict(agreement, now);
        agreement.Activate(verifiedByUserId, now);
        UpdatedAt = now;
        return agreement;
    }

    /// <summary>
    /// What would make <see cref="VerifyOperatingAgreement"/> refuse the agreement at <paramref name="now"/>, without changing
    /// anything: the same predicates in the same order, so the first blocker is the error verification would fail with and
    /// an empty list means its checks pass. A decommissioned vehicle or an agreement not pending verification is the only
    /// blocker reported (verification stops there and the later checks do not apply); the remaining checks (owner changed,
    /// ended, conflicting rights) are all reported. Lapsed agreements are read as expired (<see cref="VehicleOperatingAgreement.StatusOn"/>),
    /// exactly as verification sees them after storing their expiry. An unknown agreement fails with <c>Agreement.NotFound</c>,
    /// as verification does. A hint only: the state can change before verification runs.
    /// </summary>
    public IReadOnlyList<AgreementVerificationBlocker> VerificationBlockers(Guid agreementId, DateTimeOffset now)
    {
        if (IsDecommissioned)
        {
            return [DecommissionedBlocker];
        }

        var agreement = FindAgreement(agreementId);
        if (!IsPendingVerification(agreement))
        {
            return [NotPendingBlocker];
        }

        var blockers = new List<AgreementVerificationBlocker>();
        if (HasOwnerChanged(agreement))
        {
            blockers.Add(OwnerChangedBlocker);
        }

        if (HasEnded(agreement, now))
        {
            blockers.Add(AlreadyEndedBlocker);
        }

        if (HasConflict(agreement, now))
        {
            blockers.Add(ConflictBlocker);
        }

        return blockers;
    }

    public VehicleOperatingAgreement RejectOperatingAgreement(Guid agreementId, Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        BeginChange(now);
        var agreement = FindAgreement(agreementId);
        agreement.Reject(verifiedByUserId, reason, now);
        UpdatedAt = now;
        return agreement;
    }

    public VehicleOperatingAgreement TerminateOperatingAgreement(Guid agreementId, Guid terminatedByUserId, string? reason, DateTimeOffset now)
    {
        BeginChange(now);
        var agreement = FindAgreement(agreementId);
        agreement.Terminate(terminatedByUserId, reason, now);
        UpdatedAt = now;
        return agreement;
    }

    /// <summary>
    /// Marks active agreements past their end date (UTC date of <paramref name="now"/>, end date inclusive) as
    /// <see cref="AgreementStatus.Expired"/>; returns how many changed. Every change of the aggregate runs it first
    /// (<see cref="BeginChange"/>), so a saved change never leaves a lapsed agreement stored as active. Idempotent.
    /// </summary>
    public int ExpireLapsedAgreements(DateTimeOffset now)
    {
        var expired = _operatingAgreements.Count(a => a.ExpireIfLapsed(now));
        if (expired > 0)
        {
            UpdatedAt = now;
        }

        return expired;
    }

    /// <summary>Agreements active and within their dates on <paramref name="today"/>.</summary>
    public IReadOnlyList<VehicleOperatingAgreement> AgreementsInEffectOn(DateOnly today) =>
        _operatingAgreements.Where(a => a.IsInEffectOn(today)).ToList();

    /// <summary>
    /// Agreements in effect on <paramref name="today"/> that were granted by the current verified owner: the only ones that
    /// authorize operation (and operator access). An agreement granted by a previous owner stays on record, and either
    /// party may still terminate it, but it authorizes nothing after a transfer.
    /// </summary>
    public IReadOnlyList<VehicleOperatingAgreement> AuthorizedAgreementsOn(DateOnly today) =>
        VerifiedOwnership is { } ownership
            ? _operatingAgreements.Where(a => a.IsInEffectOn(today) && a.Owner == ownership.Owner).ToList()
            : [];

    /// <summary>Records an inspection (draft). Earlier records are never changed; an inspection number is recorded once per vehicle unless rejected.</summary>
    public VehicleInspection RecordInspection(InspectionDetails details, Guid? documentId, Guid recordedByUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        BeginChange(now);
        if (_inspections.Any(i => i.VerificationStatus != InspectionVerificationStatus.Rejected && i.InspectionNumber == details.InspectionNumber))
        {
            throw new DomainException("Inspection.NumberAlreadyRecorded", "An inspection with this number is already recorded for the vehicle.");
        }

        var inspection = VehicleInspection.Record(Id, details, documentId, recordedByUserId, now);
        _inspections.Add(inspection);
        UpdatedAt = now;
        return inspection;
    }

    public VehicleInspection SubmitInspection(Guid inspectionId, DateTimeOffset now)
    {
        BeginChange(now);
        var inspection = FindInspection(inspectionId);
        inspection.Submit(now);
        UpdatedAt = now;
        return inspection;
    }

    public VehicleInspection ApproveInspection(Guid inspectionId, Guid verifiedByUserId, DateTimeOffset now)
    {
        BeginChange(now);
        var inspection = FindInspection(inspectionId);
        inspection.Approve(verifiedByUserId, now);
        UpdatedAt = now;
        return inspection;
    }

    public VehicleInspection RejectInspection(Guid inspectionId, Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        BeginChange(now);
        var inspection = FindInspection(inspectionId);
        inspection.Reject(verifiedByUserId, reason, now);
        UpdatedAt = now;
        return inspection;
    }

    public VehicleOwnership? FindOwnershipOrNull(Guid ownershipId) => _ownerships.SingleOrDefault(o => o.Id == ownershipId);

    public VehicleOperatingAgreement? FindAgreementOrNull(Guid agreementId) => _operatingAgreements.SingleOrDefault(a => a.Id == agreementId);

    public VehicleInspection? FindInspectionOrNull(Guid inspectionId) => _inspections.SingleOrDefault(i => i.Id == inspectionId);

    private static void EnsureNotInFuture(DateOnly date, DateTimeOffset now)
    {
        if (date > Text.UtcDate(now))
        {
            throw new DomainException("Ownership.StartInFuture", "Ownership cannot start in the future.");
        }
    }

    /// <summary>The agreement's owner (copied from the verified ownership at creation) must still be the verified owner.</summary>
    private void EnsureOwnerUnchanged(VehicleOperatingAgreement agreement)
    {
        if (HasOwnerChanged(agreement))
        {
            throw Refusal(OwnerChangedBlocker);
        }
    }

    private static void EnsureNotEnded(VehicleOperatingAgreement agreement, DateTimeOffset now)
    {
        if (HasEnded(agreement, now))
        {
            throw Refusal(AlreadyEndedBlocker);
        }
    }

    /// <summary>The stored status, not the status as of today: only a stored pending agreement can be verified.</summary>
    private static bool IsPendingVerification(VehicleOperatingAgreement agreement) => agreement.Status == AgreementStatus.PendingVerification;

    private bool HasOwnerChanged(VehicleOperatingAgreement agreement) => VerifiedOwnership?.Owner != agreement.Owner;

    /// <summary>End date inclusive, compared with the UTC date of <paramref name="now"/>.</summary>
    private static bool HasEnded(VehicleOperatingAgreement agreement, DateTimeOffset now) =>
        agreement.EndDate is { } end && end < Text.UtcDate(now);

    /// <summary>Another agreement active on the UTC date of <paramref name="now"/> (lapsed ones read as expired) grants overlapping, incompatible rights.</summary>
    private bool HasConflict(VehicleOperatingAgreement agreement, DateTimeOffset now)
    {
        var today = Text.UtcDate(now);
        return _operatingAgreements.Any(other =>
            other.Id != agreement.Id
            && other.StatusOn(today) == AgreementStatus.Active
            && other.Overlaps(agreement)
            && !AgreementRights.AreCompatible(other.AgreementType, agreement.AgreementType));
    }

    private static DomainException Refusal(AgreementVerificationBlocker blocker) => new(blocker.Code, blocker.Message);

    private VehicleOwnership AddClaim(PartyReference owner, OwnershipClaimType type, DateOnly startDate, Guid? supportingDocumentId, Guid requestedByUserId, DateTimeOffset now)
    {
        var claim = VehicleOwnership.Claim(Id, owner, type, startDate, supportingDocumentId, requestedByUserId, now);
        _ownerships.Add(claim);
        UpdatedAt = now;
        return claim;
    }

    private void EnsureNoPendingClaim()
    {
        if (PendingOwnershipClaim is not null)
        {
            throw new DomainException("Ownership.ClaimPending", "An ownership claim is already pending verification.");
        }
    }

    private void EnsureNoConflict(VehicleOperatingAgreement agreement, DateTimeOffset now)
    {
        if (HasConflict(agreement, now))
        {
            throw Refusal(ConflictBlocker);
        }
    }

    private void Apply(VehicleClassification classification, VehicleSpecification specification)
    {
        VehicleTypeId = classification.VehicleType.Id;
        VehicleBodyTypeId = classification.BodyType?.Id;
        Manufacturer = specification.Manufacturer;
        Model = specification.Model;
        ManufactureYear = specification.ManufactureYear;
        Color = specification.Color;
        DesignGrossWeight = specification.DesignGrossWeight;
        PayloadCapacity = specification.PayloadCapacity;
        Length = specification.Length;
        Width = specification.Width;
        Height = specification.Height;
        Volume = specification.Volume;
        HasTrailer = specification.HasTrailer;
        TrailerType = specification.TrailerType;
        TrailerGrossWeight = specification.TrailerGrossWeight;
        TransmissionType = specification.TransmissionType;
        SpecialVehicleType = specification.SpecialVehicleType;
    }

    /// <summary>
    /// The start of every change of the aggregate: refuses a decommissioned vehicle, then persists the expiry of lapsed
    /// agreements (<see cref="ExpireLapsedAgreements"/>). Reads keep reporting expiry as of today without it
    /// (<see cref="VehicleOperatingAgreement.StatusOn"/>); this only brings the stored status in line on the next change.
    /// If the change itself is then refused, nothing is saved, the expiry included.
    /// </summary>
    private void BeginChange(DateTimeOffset now)
    {
        EnsureNotDecommissioned();
        ExpireLapsedAgreements(now);
    }

    private void EnsureNotDecommissioned()
    {
        if (IsDecommissioned)
        {
            throw Refusal(DecommissionedBlocker);
        }
    }

    private VehicleOwnership FindOwnership(Guid ownershipId) =>
        FindOwnershipOrNull(ownershipId) ?? throw new DomainException("Ownership.NotFound", "The ownership record was not found for this vehicle.");

    private VehicleOperatingAgreement FindAgreement(Guid agreementId) =>
        FindAgreementOrNull(agreementId) ?? throw new DomainException("Agreement.NotFound", "The operating agreement was not found for this vehicle.");

    private VehicleInspection FindInspection(Guid inspectionId) =>
        FindInspectionOrNull(inspectionId) ?? throw new DomainException("Inspection.NotFound", "The inspection was not found for this vehicle.");
}
