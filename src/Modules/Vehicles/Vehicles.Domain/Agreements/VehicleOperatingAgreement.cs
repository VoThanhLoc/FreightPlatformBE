using BuildingBlocks.Domain;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Agreements;

/// <summary>
/// The right of an operator (a user or an organization) to operate a vehicle, granted by its verified owner. Distinct from
/// ownership (legal title) and from carrier responsibility toward a shipper, which a future quotation or contract decides:
/// an operator is not automatically the contracting carrier. Dates are UTC calendar dates, inclusive; no end date means
/// open-ended. Agreements are never deleted: every past agreement stays as history.
/// </summary>
public sealed class VehicleOperatingAgreement : Entity<Guid>
{
    public const int ReasonMaxLength = 500;

    private VehicleOperatingAgreement(
        Guid id, Guid vehicleId, PartyType ownerType, Guid? ownerUserId, Guid? ownerOrganizationId, PartyType operatorType, Guid? operatorUserId, Guid? operatorOrganizationId,
        AgreementType agreementType, DateOnly startDate, DateOnly? endDate, Guid? agreementDocumentId, Guid createdByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleId = vehicleId;
        OwnerType = ownerType;
        OwnerUserId = ownerUserId;
        OwnerOrganizationId = ownerOrganizationId;
        OperatorType = operatorType;
        OperatorUserId = operatorUserId;
        OperatorOrganizationId = operatorOrganizationId;
        AgreementType = agreementType;
        StartDate = startDate;
        EndDate = endDate;
        AgreementDocumentId = agreementDocumentId;
        CreatedByUserId = createdByUserId;
        Status = AgreementStatus.Draft;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid VehicleId { get; private set; }

    public PartyType OwnerType { get; private set; }

    public Guid? OwnerUserId { get; private set; }

    public Guid? OwnerOrganizationId { get; private set; }

    /// <summary>The owner who granted the agreement: the vehicle's verified owner when it was created.</summary>
    public PartyReference Owner => PartyReference.FromColumns(OwnerType, OwnerUserId, OwnerOrganizationId);

    public PartyType OperatorType { get; private set; }

    public Guid? OperatorUserId { get; private set; }

    public Guid? OperatorOrganizationId { get; private set; }

    public PartyReference Operator => PartyReference.FromColumns(OperatorType, OperatorUserId, OperatorOrganizationId);

    public AgreementType AgreementType { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public AgreementStatus Status { get; private set; }

    public Guid? AgreementDocumentId { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>Set only by a platform operator's verification; never by a client.</summary>
    public DateTimeOffset? VerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset? TerminatedAt { get; private set; }

    public Guid? TerminatedByUserId { get; private set; }

    public string? TerminationReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Concurrency token of the agreement row (the vehicle row is versioned as well).</summary>
    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The status as of <paramref name="today"/>: an active agreement past its end date is reported as expired.</summary>
    public AgreementStatus StatusOn(DateOnly today) =>
        Status == AgreementStatus.Active && EndDate is { } end && end < today ? AgreementStatus.Expired : Status;

    /// <summary>Active (verified) and within its dates on <paramref name="today"/>.</summary>
    public bool IsInEffectOn(DateOnly today) =>
        StatusOn(today) == AgreementStatus.Active && StartDate <= today;

    /// <summary>
    /// Whether the agreement's status on <paramref name="today"/> still allows termination: draft, pending verification or
    /// active (an active agreement past its end date is expired and cannot be terminated).
    /// </summary>
    public bool IsTerminableOn(DateOnly today) =>
        StatusOn(today) is AgreementStatus.Draft or AgreementStatus.PendingVerification or AgreementStatus.Active;

    /// <summary>Whether the two agreements' periods share at least one day.</summary>
    public bool Overlaps(VehicleOperatingAgreement other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return StartDate <= (other.EndDate ?? DateOnly.MaxValue) && other.StartDate <= (EndDate ?? DateOnly.MaxValue);
    }

    internal static VehicleOperatingAgreement Create(Guid vehicleId, PartyReference owner, PartyReference operatorParty, AgreementType type, DateOnly startDate, DateOnly? endDate, Guid? documentId, Guid createdByUserId, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), vehicleId, owner.Type, owner.UserId, owner.OrganizationId, operatorParty.Type, operatorParty.UserId, operatorParty.OrganizationId, type, startDate, endDate, documentId, createdByUserId, now);

    internal void Submit(DateTimeOffset now)
    {
        EnsureStatus(AgreementStatus.Draft, "Agreement.NotDraft", "Only a draft agreement can be submitted for verification.");
        Status = AgreementStatus.PendingVerification;
        SubmittedAt = now;
        UpdatedAt = now;
    }

    internal void Activate(Guid verifiedByUserId, DateTimeOffset now)
    {
        EnsureStatus(AgreementStatus.PendingVerification, "Agreement.NotPending", "Only an agreement pending verification can be verified or rejected.");
        Status = AgreementStatus.Active;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        UpdatedAt = now;
    }

    internal void Reject(Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        EnsureStatus(AgreementStatus.PendingVerification, "Agreement.NotPending", "Only an agreement pending verification can be verified or rejected.");
        Status = AgreementStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = Reason.Require(reason, ReasonMaxLength, "Agreement.ReasonInvalid");
        UpdatedAt = now;
    }

    internal void Terminate(Guid terminatedByUserId, string? reason, DateTimeOffset now)
    {
        if (!IsTerminableOn(Text.UtcDate(now)))
        {
            throw new DomainException("Agreement.NotTerminable", "Only a draft, pending or active agreement can be terminated.");
        }

        if (!Text.TryOptional(reason, ReasonMaxLength, out var normalized))
        {
            throw new DomainException("Agreement.ReasonInvalid", $"The reason can have at most {ReasonMaxLength} characters.");
        }

        Status = AgreementStatus.Terminated;
        TerminatedAt = now;
        TerminatedByUserId = terminatedByUserId;
        TerminationReason = normalized;
        UpdatedAt = now;
    }

    /// <summary>Persists <see cref="AgreementStatus.Expired"/> for an active agreement past its end date; true when changed.</summary>
    internal bool ExpireIfLapsed(DateTimeOffset now)
    {
        if (StatusOn(Text.UtcDate(now)) != AgreementStatus.Expired || Status == AgreementStatus.Expired)
        {
            return false;
        }

        Status = AgreementStatus.Expired;
        UpdatedAt = now;
        return true;
    }

    private void EnsureStatus(AgreementStatus expected, string code, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(code, message);
        }
    }
}
