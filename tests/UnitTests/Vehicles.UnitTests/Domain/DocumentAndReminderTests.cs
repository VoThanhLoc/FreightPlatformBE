using Vehicles.Domain.Documents;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.Reminders;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class DocumentAndReminderTests
{
    private static DocumentFile File()
    {
        Assert.True(DocumentFile.TryCreate("registration.pdf", "application/pdf", 1024, out var file, out _));
        return file;
    }

    [Fact]
    public void Registered_documents_wait_for_their_file_and_cannot_be_submitted_without_it()
    {
        var vehicleId = Guid.CreateVersion7();
        var document = VehicleDocument.Register(vehicleId, VehicleDocumentType.VehicleRegistration, File(), Today.AddYears(-1), Today.AddYears(4), OwnerUser, Now);

        Assert.Equal(VehicleDocumentStatus.PendingUpload, document.Status);
        Assert.Null(document.UploadedAt);
        Assert.Equal($"vehicles/{vehicleId:N}/documents/{document.Id:N}", document.FileStorageKey);
        Fails(() => document.SubmitForVerification(Now), "Document.FileNotUploaded");

        document.MarkUploaded(Now);
        document.SubmitForVerification(Now);
        document.Verify(PlatformOperator, Now);
        Assert.Equal(VehicleDocumentStatus.Verified, document.Status);
    }

    [Fact]
    public void Document_dates_and_visibility_rules()
    {
        Fails(() => VehicleDocument.Register(Guid.CreateVersion7(), VehicleDocumentType.Other, File(), Today.AddDays(1), null, OwnerUser, Now), "Document.DatesInvalid");
        Fails(() => VehicleDocument.Register(Guid.CreateVersion7(), VehicleDocumentType.Other, File(), Today, Today.AddDays(-1), OwnerUser, Now), "Document.DatesInvalid");

        Assert.True(VehicleDocument.IsVisibleToOperators(VehicleDocumentType.VehicleRegistration));
        Assert.True(VehicleDocument.IsVisibleToOperators(VehicleDocumentType.InspectionCertificate));
        Assert.False(VehicleDocument.IsVisibleToOperators(VehicleDocumentType.OwnershipProof));
        Assert.False(VehicleDocument.IsVisibleToOperators(VehicleDocumentType.OperatingAgreement));
        Assert.False(VehicleDocument.IsVisibleToOperators(VehicleDocumentType.Other));
    }

    [Fact]
    public void A_reminder_is_due_fifteen_days_before_expiry()
    {
        var vehicle = Owned();
        var inspection = ApprovedInspection(vehicle, Inspection(expiresAt: Now.AddDays(60)));

        var reminder = InspectionExpiryReminder.ScheduleFor(inspection, Now)!;

        Assert.Equal(Now.AddDays(45), reminder.DueAt);
        Assert.Equal(ReminderAction.Wait, reminder.Evaluate(Now.AddDays(44), true, false).Action);
        Assert.Equal(ReminderAction.Dispatch, reminder.Evaluate(Now.AddDays(45), true, false).Action);
        Assert.Equal(15, reminder.DaysUntilExpiry(Now.AddDays(45)));
    }

    [Fact]
    public void Inspections_expiring_within_fifteen_days_are_reminded_at_once_and_expired_ones_never()
    {
        var vehicle = Owned();
        var soon = ApprovedInspection(vehicle, Inspection("KD-1", expiresAt: Now.AddDays(5)));
        Assert.Equal(Now, InspectionExpiryReminder.ScheduleFor(soon, Now)!.DueAt);

        var expired = ApprovedInspection(vehicle, Inspection("KD-2", Now.AddMonths(-7), expiresAt: Now.AddDays(-1)));
        Assert.Null(InspectionExpiryReminder.ScheduleFor(expired, Now));

        var failed = ApprovedInspection(vehicle, Inspection("KD-3", status: InspectionStatus.Failed));
        Assert.Null(InspectionExpiryReminder.ScheduleFor(failed, Now));

        var draft = vehicle.RecordInspection(Inspection("KD-4"), null, OwnerUser, Now);
        Assert.Null(InspectionExpiryReminder.ScheduleFor(draft, Now));
    }

    [Fact]
    public void Obsolete_or_misleading_reminders_are_suppressed_instead_of_sent()
    {
        var vehicle = Owned();
        var inspection = ApprovedInspection(vehicle, Inspection(expiresAt: Now.AddDays(20)));
        var reminder = InspectionExpiryReminder.ScheduleFor(inspection, Now)!;

        Assert.Equal(new ReminderDecision(ReminderAction.Suppress, ReminderSuppressionReason.Expired), reminder.Evaluate(Now.AddDays(20), true, false));
        Assert.Equal(new ReminderDecision(ReminderAction.Suppress, ReminderSuppressionReason.Superseded), reminder.Evaluate(Now.AddDays(6), false, false));
        Assert.Equal(new ReminderDecision(ReminderAction.Suppress, ReminderSuppressionReason.VehicleDecommissioned), reminder.Evaluate(Now.AddDays(6), true, true));

        reminder.Suppress(ReminderSuppressionReason.Superseded, Now);
        Assert.Equal(ReminderAction.None, reminder.Evaluate(Now.AddDays(6), true, false).Action);
        Fails(() => reminder.MarkDispatched(Now), "Reminder.NotPending");
    }

    [Fact]
    public void Dispatch_is_idempotent_and_failures_are_retried_with_back_off_then_given_up()
    {
        var vehicle = Owned();
        var inspection = ApprovedInspection(vehicle, Inspection(expiresAt: Now.AddDays(10)));

        var dispatched = InspectionExpiryReminder.ScheduleFor(inspection, Now)!;
        Assert.True(dispatched.MarkDispatched(Now));
        Assert.False(dispatched.MarkDispatched(Now.AddMinutes(1)));
        Assert.Equal(1, dispatched.AttemptCount);
        Assert.Equal(ReminderAction.None, dispatched.Evaluate(Now.AddMinutes(2), true, false).Action);

        var failing = InspectionExpiryReminder.ScheduleFor(inspection, Now)!;
        failing.RecordFailedAttempt(Now);
        Assert.Equal(Now.AddMinutes(1), failing.NextAttemptAt);
        Assert.Equal(ReminderAction.Wait, failing.Evaluate(Now.AddSeconds(30), true, false).Action);
        Assert.Equal(ReminderAction.Dispatch, failing.Evaluate(Now.AddMinutes(1), true, false).Action);
        failing.RecordFailedAttempt(Now);
        Assert.Equal(Now.AddMinutes(2), failing.NextAttemptAt);
        for (var i = 2; i < InspectionExpiryReminder.MaxAttempts; i++)
        {
            failing.RecordFailedAttempt(Now);
        }

        Assert.Equal(ReminderStatus.Failed, failing.Status);
        Assert.Equal(ReminderAction.None, failing.Evaluate(Now.AddDays(1), true, false).Action);
    }
}
