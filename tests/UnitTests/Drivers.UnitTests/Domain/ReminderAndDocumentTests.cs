using BuildingBlocks.Domain;
using Drivers.Domain.Documents;
using Drivers.Domain.Reminders;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class ReminderAndDocumentTests
{
    [Fact]
    public void A_reminder_is_due_15_days_before_the_end_of_the_last_valid_day()
    {
        var driver = NewDriver();
        var license = Verified(driver, expiresOn: Today.AddDays(40));
        var reminder = LicenseExpiryReminder.ScheduleFor(license, Now)!;

        var expiresAt = new DateTimeOffset(Today.AddDays(41).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        Assert.Equal(expiresAt, reminder.LicenseExpiresAt);
        Assert.Equal(expiresAt.AddDays(-15), reminder.DueAt);
        Assert.Equal(ReminderStatus.Pending, reminder.Status);
        Assert.Equal(ReminderAction.Wait, reminder.Evaluate(Now, licenseIsCurrent: true).Action);
        Assert.Equal(ReminderAction.Dispatch, reminder.Evaluate(reminder.DueAt, licenseIsCurrent: true).Action);
        Assert.Equal(15, reminder.DaysUntilExpiry(reminder.DueAt));
    }

    [Fact]
    public void A_licence_expiring_within_15_days_is_reminded_now_and_unverified_licences_never()
    {
        var driver = NewDriver();
        var soon = Verified(driver, expiresOn: Today.AddDays(3));
        Assert.Equal(Now, LicenseExpiryReminder.ScheduleFor(soon, Now)!.DueAt);

        Assert.Null(LicenseExpiryReminder.ScheduleFor(Draft(driver, "BE", number: "790123456700"), Now));
        Assert.Null(LicenseExpiryReminder.ScheduleFor(soon, Now.AddDays(10)));
    }

    [Fact]
    public void Obsolete_or_misleading_reminders_are_suppressed()
    {
        var driver = NewDriver();
        var license = Verified(driver, expiresOn: Today.AddDays(10));
        var reminder = LicenseExpiryReminder.ScheduleFor(license, Now)!;

        Assert.Equal(new ReminderDecision(ReminderAction.Suppress, ReminderSuppressionReason.Superseded), reminder.Evaluate(Now, licenseIsCurrent: false));
        Assert.Equal(new ReminderDecision(ReminderAction.Suppress, ReminderSuppressionReason.Expired), reminder.Evaluate(Now.AddDays(12), licenseIsCurrent: true));

        reminder.Suppress(ReminderSuppressionReason.Superseded, Now);
        Assert.Equal(ReminderAction.None, reminder.Evaluate(Now, licenseIsCurrent: true).Action);
        Assert.Equal("Reminder.NotPending", Assert.Throws<DomainException>(() => reminder.MarkDispatched(Now)).Code);
    }

    [Fact]
    public void Dispatch_is_idempotent_and_failures_back_off_then_give_up()
    {
        var driver = NewDriver();
        var license = Verified(driver, expiresOn: Today.AddDays(10));
        var reminder = LicenseExpiryReminder.ScheduleFor(license, Now)!;

        reminder.RecordFailedAttempt(Now);
        Assert.Equal(Now.AddMinutes(1), reminder.NextAttemptAt);
        Assert.Equal(ReminderAction.Wait, reminder.Evaluate(Now.AddSeconds(30), licenseIsCurrent: true).Action);
        Assert.True(reminder.MarkDispatched(Now.AddMinutes(2)));
        Assert.False(reminder.MarkDispatched(Now.AddMinutes(3)));
        Assert.Equal(2, reminder.AttemptCount);

        var failing = LicenseExpiryReminder.ScheduleFor(license, Now)!;
        for (var i = 0; i < LicenseExpiryReminder.MaxAttempts; i++)
        {
            failing.RecordFailedAttempt(Now);
        }

        Assert.Equal(ReminderStatus.Failed, failing.Status);
    }

    [Fact]
    public void Documents_are_metadata_waiting_for_a_file_and_only_some_types_are_shown_to_organizations()
    {
        Assert.True(DocumentFile.TryCreate("licence.pdf", "application/pdf", 1024, out var file, out _));
        var driverId = Guid.CreateVersion7();
        var document = DriverDocument.Register(driverId, DriverDocumentType.DrivingLicense, file!, Today.AddYears(-1), Today.AddYears(4), driverId, Now);

        Assert.Equal(DriverDocumentStatus.PendingUpload, document.Status);
        Assert.Null(document.UploadedAt);
        Assert.Equal($"drivers/{driverId:N}/documents/{document.Id:N}", document.FileStorageKey);
        Assert.True(document.CanSupportLicense);
        Assert.True(DriverDocument.IsVisibleToOrganizations(DriverDocumentType.DrivingLicense));
        Assert.True(DriverDocument.IsVisibleToOrganizations(DriverDocumentType.HealthCertificate));
        Assert.False(DriverDocument.IsVisibleToOrganizations(DriverDocumentType.IdentityCard));
        Assert.False(DriverDocument.IsVisibleToOrganizations(DriverDocumentType.Other));

        Assert.Equal("Document.DatesInvalid", Assert.Throws<DomainException>(() => DriverDocument.Register(driverId, DriverDocumentType.Other, file!, Today.AddDays(1), null, driverId, Now)).Code);
        Assert.False(DocumentFile.TryCreate("../etc/passwd", "application/pdf", 10, out _, out var failure));
        Assert.Equal("Document.FileNameInvalid", failure!.Code);
    }
}
