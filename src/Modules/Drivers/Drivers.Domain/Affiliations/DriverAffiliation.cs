using BuildingBlocks.Domain;
using Drivers.Domain.Common;

namespace Drivers.Domain.Affiliations;

/// <summary>
/// A driver working for a transport organization over a period: <c>ACTIVE ⇄ SUSPENDED → TERMINATED</c>. Part of the
/// <see cref="Drivers.Driver"/> aggregate; at most one open (not terminated) affiliation per organization. Terminated
/// affiliations are kept as history. The organization is referenced by id only (Organizations module, no foreign key).
/// Consent: an affiliation can only be created for a user who is an active member with the <c>DRIVER</c> role of that
/// organization, i.e. who accepted the organization's invitation (checked by the application layer).
/// </summary>
public sealed class DriverAffiliation : Entity<Guid>
{
    public const int ReasonMaxLength = 500;

    // Also used by EF Core when materializing.
    private DriverAffiliation(Guid id, Guid driverId, Guid organizationId, AffiliationType affiliationType, DateOnly startDate, Guid createdByUserId, DateTimeOffset createdAt)
        : base(id)
    {
        DriverId = driverId;
        OrganizationId = organizationId;
        AffiliationType = affiliationType;
        StartDate = startDate;
        CreatedByUserId = createdByUserId;
        Status = AffiliationStatus.Active;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid DriverId { get; private set; }

    public Guid OrganizationId { get; private set; }

    public AffiliationType AffiliationType { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>Set when the affiliation is terminated (last day).</summary>
    public DateOnly? EndDate { get; private set; }

    public AffiliationStatus Status { get; private set; }

    /// <summary>Reason of the latest suspension or termination.</summary>
    public string? StatusReason { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public Guid? LastChangedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public bool IsOpen => Status != AffiliationStatus.Terminated;

    /// <summary>Active and started: the driver works for the organization today.</summary>
    public bool IsInEffectOn(DateOnly today) => Status == AffiliationStatus.Active && StartDate <= today;

    internal static DriverAffiliation Create(Guid driverId, Guid organizationId, AffiliationType type, DateOnly startDate, Guid createdByUserId, DateTimeOffset now)
    {
        if (!Enum.IsDefined(type))
        {
            throw new DomainException("Affiliation.TypeInvalid", "The affiliation type must be EMPLOYEE or CONTRACTOR.");
        }

        if (startDate > Text.UtcDate(now).AddYears(1))
        {
            throw new DomainException("Affiliation.StartTooFarAhead", "An affiliation cannot start more than one year from today.");
        }

        return new DriverAffiliation(Guid.CreateVersion7(), driverId, organizationId, type, startDate, createdByUserId, now);
    }

    internal void Suspend(string? reason, Guid actorUserId, DateTimeOffset now)
    {
        if (Status != AffiliationStatus.Active)
        {
            throw new DomainException("Affiliation.NotActive", "Only an active affiliation can be suspended.");
        }

        StatusReason = Reason.Require(reason, ReasonMaxLength, "Affiliation.ReasonInvalid");
        Status = AffiliationStatus.Suspended;
        Touch(actorUserId, now);
    }

    internal void Reactivate(Guid actorUserId, DateTimeOffset now)
    {
        if (Status != AffiliationStatus.Suspended)
        {
            throw new DomainException("Affiliation.NotSuspended", "Only a suspended affiliation can be reactivated.");
        }

        StatusReason = null;
        Status = AffiliationStatus.Active;
        Touch(actorUserId, now);
    }

    internal void Terminate(string? reason, Guid actorUserId, DateTimeOffset now)
    {
        if (Status == AffiliationStatus.Terminated)
        {
            throw new DomainException("Affiliation.AlreadyTerminated", "The affiliation is already terminated.");
        }

        StatusReason = Reason.Require(reason, ReasonMaxLength, "Affiliation.ReasonInvalid");
        var today = Text.UtcDate(now);
        EndDate = today < StartDate ? StartDate : today;
        Status = AffiliationStatus.Terminated;
        Touch(actorUserId, now);
    }

    private void Touch(Guid actorUserId, DateTimeOffset now)
    {
        LastChangedByUserId = actorUserId;
        UpdatedAt = now;
    }
}
