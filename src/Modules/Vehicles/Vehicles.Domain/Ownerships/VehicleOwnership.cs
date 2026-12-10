using BuildingBlocks.Domain;
using Vehicles.Domain.Common;

namespace Vehicles.Domain.Ownerships;

/// <summary>
/// One period of (claimed or verified) legal ownership of a vehicle. Records are never deleted or overwritten: a transfer
/// ends the previous record and adds a new one, so the full ownership history is kept. Dates are UTC calendar dates and
/// inclusive: the owner owned the vehicle from <see cref="OwnershipStartDate"/> through <see cref="OwnershipEndDate"/>.
/// Ownership is legal title only: it does not say who operates the vehicle (see operating agreements).
/// </summary>
public sealed class VehicleOwnership : Entity<Guid>
{
    public const int RejectionReasonMaxLength = 500;

    private VehicleOwnership(Guid id, Guid vehicleId, PartyType ownerType, Guid? ownerUserId, Guid? ownerOrganizationId, OwnershipClaimType claimType, DateOnly ownershipStartDate, Guid? supportingDocumentId, Guid requestedByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleId = vehicleId;
        OwnerType = ownerType;
        OwnerUserId = ownerUserId;
        OwnerOrganizationId = ownerOrganizationId;
        ClaimType = claimType;
        OwnershipStartDate = ownershipStartDate;
        SupportingDocumentId = supportingDocumentId;
        RequestedByUserId = requestedByUserId;
        Status = OwnershipStatus.PendingVerification;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid VehicleId { get; private set; }

    public PartyType OwnerType { get; private set; }

    public Guid? OwnerUserId { get; private set; }

    public Guid? OwnerOrganizationId { get; private set; }

    public PartyReference Owner => PartyReference.FromColumns(OwnerType, OwnerUserId, OwnerOrganizationId);

    public OwnershipClaimType ClaimType { get; private set; }

    public DateOnly OwnershipStartDate { get; private set; }

    /// <summary>Last day of ownership; set when a verified transfer ends it.</summary>
    public DateOnly? OwnershipEndDate { get; private set; }

    public OwnershipStatus Status { get; private set; }

    /// <summary>A document of the same vehicle proving the ownership (registration certificate, bill of sale).</summary>
    public Guid? SupportingDocumentId { get; private set; }

    /// <summary>The user who filed the claim or requested the transfer.</summary>
    public Guid RequestedByUserId { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    /// <summary>The platform operator who verified or rejected the claim.</summary>
    public Guid? VerifiedByUserId { get; private set; }

    public string? RejectionReason { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    internal static VehicleOwnership Claim(Guid vehicleId, PartyReference owner, OwnershipClaimType claimType, DateOnly startDate, Guid? supportingDocumentId, Guid requestedByUserId, DateTimeOffset now) =>
        new(Guid.CreateVersion7(), vehicleId, owner.Type, owner.UserId, owner.OrganizationId, claimType, startDate, supportingDocumentId, requestedByUserId, now);

    internal void Verify(Guid verifiedByUserId, DateTimeOffset now)
    {
        EnsurePending();
        Status = OwnershipStatus.Verified;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        UpdatedAt = now;
    }

    internal void Reject(Guid verifiedByUserId, string reason, DateTimeOffset now)
    {
        EnsurePending();
        Status = OwnershipStatus.Rejected;
        VerifiedAt = now;
        VerifiedByUserId = verifiedByUserId;
        RejectionReason = Reason.Require(reason, RejectionReasonMaxLength, "Ownership.RejectionReasonInvalid");
        UpdatedAt = now;
    }

    internal void Cancel(DateTimeOffset now)
    {
        EnsurePending();
        Status = OwnershipStatus.Cancelled;
        UpdatedAt = now;
    }

    internal void End(DateOnly lastDay, DateTimeOffset now)
    {
        if (Status != OwnershipStatus.Verified)
        {
            throw new DomainException("Ownership.NotVerified", "Only a verified ownership can end.");
        }

        if (lastDay < OwnershipStartDate)
        {
            throw new DomainException("Ownership.PeriodsOverlap", "A transfer must take effect after the current ownership started.");
        }

        Status = OwnershipStatus.Ended;
        OwnershipEndDate = lastDay;
        UpdatedAt = now;
    }

    private void EnsurePending()
    {
        if (Status != OwnershipStatus.PendingVerification)
        {
            throw new DomainException("Ownership.NotPending", "Only a pending ownership claim can be verified, rejected or withdrawn.");
        }
    }
}
