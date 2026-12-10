using BuildingBlocks.Domain;
using Vehicles.Domain.Inspections;

namespace Vehicles.Domain.Reminders;

/// <summary>
/// A scheduled "your inspection expires soon" reminder for a vehicle's owner, kept apart from the vehicle's own state.
/// One row per inspection and reminder type (unique index), so scheduling twice never creates a second reminder.
/// The reminder is evaluated again when it is processed: it is suppressed instead of sent when the inspection was replaced
/// by a newer one, has already expired, or the vehicle was decommissioned. Delivery itself belongs to the future
/// Notifications module, which receives <c>VehicleInspectionExpiringIntegrationEvent</c> with the reminder id as event id
/// (idempotency key); failed hand-overs are retried with back-off.
/// </summary>
public sealed class InspectionExpiryReminder : Entity<Guid>
{
    public const int MaxAttempts = 5;

    /// <summary>How long before expiry the owner is reminded.</summary>
    public static readonly TimeSpan LeadTime = TimeSpan.FromDays(15);

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(6);

    private InspectionExpiryReminder(Guid id, Guid vehicleId, Guid inspectionId, ReminderType reminderType, DateTimeOffset inspectionExpiresAt, DateTimeOffset dueAt, DateTimeOffset createdAt)
        : base(id)
    {
        VehicleId = vehicleId;
        InspectionId = inspectionId;
        ReminderType = reminderType;
        InspectionExpiresAt = inspectionExpiresAt;
        DueAt = dueAt;
        Status = ReminderStatus.Pending;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid VehicleId { get; private set; }

    public Guid InspectionId { get; private set; }

    public ReminderType ReminderType { get; private set; }

    public DateTimeOffset InspectionExpiresAt { get; private set; }

    /// <summary>When the reminder should go out (UTC): <see cref="LeadTime"/> before expiry, or at scheduling if that is already past.</summary>
    public DateTimeOffset DueAt { get; private set; }

    public ReminderStatus Status { get; private set; }

    public ReminderSuppressionReason? SuppressionReason { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    /// <summary>Earliest next attempt after a failure.</summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    public DateTimeOffset? DispatchedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>
    /// The reminder for an approved, passed inspection; null when there is nothing to remind about (not approved, failed,
    /// or already expired: an expired inspection gets no "expires soon" reminder).
    /// </summary>
    public static InspectionExpiryReminder? ScheduleFor(VehicleInspection inspection, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        if (!inspection.IsApproved || inspection.Status != InspectionStatus.Passed || inspection.ExpiresAt is not { } expiresAt || expiresAt <= now)
        {
            return null;
        }

        var dueAt = expiresAt - LeadTime;
        return new InspectionExpiryReminder(Guid.CreateVersion7(), inspection.VehicleId, inspection.Id, ReminderType.InspectionExpiring, expiresAt, dueAt > now ? dueAt : now, now);
    }

    /// <param name="inspectionIsCurrent">Whether the inspection is still the vehicle's current (latest approved) inspection.</param>
    /// <param name="vehicleDecommissioned">Whether the vehicle has been decommissioned.</param>
    public ReminderDecision Evaluate(DateTimeOffset now, bool inspectionIsCurrent, bool vehicleDecommissioned)
    {
        if (Status != ReminderStatus.Pending)
        {
            return new(ReminderAction.None);
        }

        if (now >= InspectionExpiresAt)
        {
            return new(ReminderAction.Suppress, ReminderSuppressionReason.Expired);
        }

        if (!inspectionIsCurrent)
        {
            return new(ReminderAction.Suppress, ReminderSuppressionReason.Superseded);
        }

        if (vehicleDecommissioned)
        {
            return new(ReminderAction.Suppress, ReminderSuppressionReason.VehicleDecommissioned);
        }

        return now < DueAt || (NextAttemptAt is { } next && now < next)
            ? new(ReminderAction.Wait)
            : new(ReminderAction.Dispatch);
    }

    /// <summary>Whole days left until expiry (for the notification text), never negative.</summary>
    public int DaysUntilExpiry(DateTimeOffset now) => Math.Max(0, (int)Math.Ceiling((InspectionExpiresAt - now).TotalDays));

    public void Suppress(ReminderSuppressionReason reason, DateTimeOffset now)
    {
        EnsurePending();
        Status = ReminderStatus.Suppressed;
        SuppressionReason = reason;
        UpdatedAt = now;
    }

    /// <summary>Records the successful hand-over. Returns false (and changes nothing) when it was already dispatched.</summary>
    public bool MarkDispatched(DateTimeOffset now)
    {
        if (Status == ReminderStatus.Dispatched)
        {
            return false;
        }

        EnsurePending();
        Status = ReminderStatus.Dispatched;
        AttemptCount++;
        LastAttemptAt = now;
        DispatchedAt = now;
        NextAttemptAt = null;
        UpdatedAt = now;
        return true;
    }

    /// <summary>Records a failed hand-over: retried with exponential back-off (1, 2, 4, ... minutes, at most 6 hours), up to <see cref="MaxAttempts"/>.</summary>
    public void RecordFailedAttempt(DateTimeOffset now)
    {
        EnsurePending();
        AttemptCount++;
        LastAttemptAt = now;
        UpdatedAt = now;
        if (AttemptCount >= MaxAttempts)
        {
            Status = ReminderStatus.Failed;
            NextAttemptAt = null;
            return;
        }

        var delay = TimeSpan.FromMinutes(Math.Pow(2, AttemptCount - 1));
        NextAttemptAt = now + (delay < MaxRetryDelay ? delay : MaxRetryDelay);
    }

    private void EnsurePending()
    {
        if (Status != ReminderStatus.Pending)
        {
            throw new DomainException("Reminder.NotPending", "Only a pending reminder can be dispatched, retried or suppressed.");
        }
    }
}
