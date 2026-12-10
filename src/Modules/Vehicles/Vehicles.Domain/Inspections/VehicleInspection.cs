using BuildingBlocks.Domain;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Inspections;

/// <summary>
/// One technical inspection of a vehicle. Records are append-only history: a new inspection is a new record and never
/// overwrites a previous one. Only an <see cref="InspectionVerificationStatus.Approved"/> record counts; the vehicle's
/// current inspection is its latest approved record (by inspection date).
/// </summary>
public sealed class VehicleInspection : Entity<Guid>
{
    public const int RejectionReasonMaxLength = 500;

    private VehicleInspection(Guid id, Guid vehicleId, string inspectionNumber, string? inspectionCenter, DateTimeOffset inspectedAt, InspectionStatus status, DateTimeOffset? validFrom, DateTimeOffset? expiresAt, Guid? documentId, Guid recordedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleId = vehicleId;
        InspectionNumber = inspectionNumber;
        InspectionCenter = inspectionCenter;
        InspectedAt = inspectedAt;
        Status = status;
        ValidFrom = validFrom;
        ExpiresAt = expiresAt;
        DocumentId = documentId;
        RecordedByUserId = recordedByUserId;
        VerificationStatus = InspectionVerificationStatus.Draft;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid VehicleId { get; private set; }

    public string InspectionNumber { get; private set; }

    public string? InspectionCenter { get; private set; }

    public DateTimeOffset InspectedAt { get; private set; }

    public DateTimeOffset? ValidFrom { get; private set; }

    /// <summary>End of validity (exclusive).</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    public InspectionStatus Status { get; private set; }

    /// <summary>The inspection certificate among the vehicle's documents.</summary>
    public Guid? DocumentId { get; private set; }

    public InspectionVerificationStatus VerificationStatus { get; private set; }

    public Guid RecordedByUserId { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsApproved => VerificationStatus == InspectionVerificationStatus.Approved;

    /// <summary>A passed, approved inspection whose validity covers <paramref name="instant"/>.</summary>
    public bool IsValidAt(DateTimeOffset instant) =>
        IsApproved && Status == InspectionStatus.Passed && ValidFrom <= instant && instant < ExpiresAt;

    internal static VehicleInspection Record(Guid vehicleId, InspectionDetails details, Guid? documentId, Guid recordedByUserId, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), vehicleId, details.InspectionNumber, details.InspectionCenter, details.InspectedAt, details.Status, details.ValidFrom, details.ExpiresAt, documentId, recordedByUserId, now);

    internal void Submit(DateTimeOffset now)
    {
        if (VerificationStatus != InspectionVerificationStatus.Draft)
        {
            throw new DomainException("Inspection.NotDraft", "Only a draft inspection record can be submitted for verification.");
        }

        VerificationStatus = InspectionVerificationStatus.PendingVerification;
        SubmittedAt = now;
        UpdatedAt = now;
    }

    internal void Approve(Guid verifiedByUserId, DateTimeOffset now)
    {
        EnsurePending();
        VerificationStatus = InspectionVerificationStatus.Approved;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        UpdatedAt = now;
    }

    internal void Reject(Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        EnsurePending();
        VerificationStatus = InspectionVerificationStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = Reason.Require(reason, RejectionReasonMaxLength, "Inspection.RejectionReasonInvalid");
        UpdatedAt = now;
    }

    private void EnsurePending()
    {
        if (VerificationStatus != InspectionVerificationStatus.PendingVerification)
        {
            throw new DomainException("Inspection.NotPending", "Only an inspection record pending verification can be approved or rejected.");
        }
    }
}
