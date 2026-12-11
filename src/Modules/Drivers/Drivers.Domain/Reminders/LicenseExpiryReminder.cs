using BuildingBlocks.Domain;
using Drivers.Domain.Licenses;

namespace Drivers.Domain.Reminders;

/// <summary>
/// A scheduled "your driving licence expires soon" reminder for the driver, kept apart from the driver's own state (same
/// pattern as the Vehicles inspection reminders). One row per licence record and reminder type (unique index), so
/// scheduling twice never creates a second reminder. It is evaluated again when processed and suppressed instead of sent
/// when the licence was superseded by a renewal or has already expired. Delivery belongs to the future Notifications
/// module (<c>DriverLicenseExpiringIntegrationEvent</c>, event id = reminder id); nothing dispatches reminders yet, so
/// none is ever marked dispatched today.
/// </summary>
public sealed class LicenseExpiryReminder : Entity<Guid>
{
    public const int MaxAttempts = 5;

    /// <summary>How long before expiry the driver is reminded.</summary>
    public static readonly TimeSpan LeadTime = TimeSpan.FromDays(15);

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(6);

    // Also used by EF Core when materializing.
    private LicenseExpiryReminder(Guid id, Guid driverId, Guid licenseId, ReminderType reminderType, DateTimeOffset licenseExpiresAt, DateTimeOffset dueAt, DateTimeOffset createdAt)
        : base(id)
    {
        DriverId = driverId;
        LicenseId = licenseId;
        ReminderType = reminderType;
        LicenseExpiresAt = licenseExpiresAt;
        DueAt = dueAt;
        Status = ReminderStatus.Pending;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid DriverId { get; private set; }

    public Guid LicenseId { get; private set; }

    public ReminderType ReminderType { get; private set; }

    /// <summary>End of the licence's last valid day (UTC).</summary>
    public DateTimeOffset LicenseExpiresAt { get; private set; }

    /// <summary><see cref="LeadTime"/> before expiry, or the scheduling time if that is already past.</summary>
    public DateTimeOffset DueAt { get; private set; }

    public ReminderStatus Status { get; private set; }

    public ReminderSuppressionReason? SuppressionReason { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset? LastAttemptAt { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public DateTimeOffset? DispatchedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>The reminder for a verified licence with an expiry; null when there is nothing to remind about (not verified, no expiry, already expired).</summary>
    public static LicenseExpiryReminder? ScheduleFor(DriverLicense license, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(license);
        if (!license.IsVerified || license.ExpiresAt is not { } expiresAt || expiresAt <= now)
        {
            return null;
        }

        var dueAt = expiresAt - LeadTime;
        return new LicenseExpiryReminder(Guid.CreateVersion7(), license.DriverId, license.Id, ReminderType.LicenseExpiring, expiresAt, dueAt > now ? dueAt : now, now);
    }

    /// <param name="licenseIsCurrent">Whether the licence record is still verified (not superseded by a renewal).</param>
    public ReminderDecision Evaluate(DateTimeOffset now, bool licenseIsCurrent)
    {
        if (Status != ReminderStatus.Pending)
        {
            return new(ReminderAction.None);
        }

        if (now >= LicenseExpiresAt)
        {
            return new(ReminderAction.Suppress, ReminderSuppressionReason.Expired);
        }

        if (!licenseIsCurrent)
        {
            return new(ReminderAction.Suppress, ReminderSuppressionReason.Superseded);
        }

        return now < DueAt || (NextAttemptAt is { } next && now < next)
            ? new(ReminderAction.Wait)
            : new(ReminderAction.Dispatch);
    }

    public int DaysUntilExpiry(DateTimeOffset now) => Math.Max(0, (int)Math.Ceiling((LicenseExpiresAt - now).TotalDays));

    public void Suppress(ReminderSuppressionReason reason, DateTimeOffset now)
    {
        EnsurePending();
        Status = ReminderStatus.Suppressed;
        SuppressionReason = reason;
        UpdatedAt = now;
    }

    /// <summary>Records the successful hand-over to a dispatcher. Returns false (and changes nothing) when already dispatched.</summary>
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
