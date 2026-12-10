using Vehicles.Domain.Inspections;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class InspectionTests
{
    [Fact]
    public void Inspection_dates_are_validated()
    {
        static string? Code(DateTimeOffset inspectedAt, InspectionStatus status, DateTimeOffset? from, DateTimeOffset? expires) =>
            InspectionDetails.TryCreate("KD-1", null, inspectedAt, status, from, expires, Now, out _, out var failure) ? null : failure.Code;

        Assert.Equal("Inspection.InspectedInFuture", Code(Now.AddHours(1), InspectionStatus.Passed, Now, Now.AddMonths(6)));
        Assert.Equal("Inspection.ValidityRequired", Code(Now, InspectionStatus.Passed, Now, null));
        Assert.Equal("Inspection.ExpiryInvalid", Code(Now, InspectionStatus.Passed, Now, Now));
        Assert.Equal("Inspection.ValidFromBeforeInspection", Code(Now, InspectionStatus.Passed, Now.AddDays(-1), Now.AddMonths(6)));
        Assert.Equal("Inspection.ValidityNotAllowed", Code(Now, InspectionStatus.Failed, Now, Now.AddMonths(6)));
        Assert.Null(Code(Now, InspectionStatus.Failed, null, null));
        Assert.Null(Code(Now, InspectionStatus.Passed, new DateTimeOffset(Now.UtcDateTime.Date, TimeSpan.Zero), Now.AddMonths(6)));
        Assert.False(InspectionDetails.TryCreate("  ", null, Now, InspectionStatus.Failed, null, null, Now, out _, out var number));
        Assert.Equal("Inspection.NumberInvalid", number.Code);
    }

    [Fact]
    public void New_inspections_never_overwrite_history_and_numbers_are_recorded_once()
    {
        var vehicle = Owned();
        var first = ApprovedInspection(vehicle, Inspection("kd-0001", Now.AddMonths(-7), expiresAt: Now.AddMonths(-1)));
        var second = ApprovedInspection(vehicle, Inspection("KD-0002"));

        Assert.Equal(2, vehicle.Inspections.Count);
        Assert.Equal("KD-0001", first.InspectionNumber);
        Assert.Same(second, vehicle.CurrentInspection);
        Fails(() => vehicle.RecordInspection(Inspection("KD-0002"), null, OwnerUser, Now), "Inspection.NumberAlreadyRecorded");
    }

    [Fact]
    public void A_rejected_record_frees_its_number()
    {
        var vehicle = Owned();
        var draft = vehicle.RecordInspection(Inspection("KD-9"), null, OwnerUser, Now);
        vehicle.SubmitInspection(draft.Id, Now);
        vehicle.RejectInspection(draft.Id, PlatformOperator, "Certificate number does not match the registry.", Now);

        var corrected = vehicle.RecordInspection(Inspection("KD-9"), null, OwnerUser, Now);
        Assert.Equal(InspectionVerificationStatus.Draft, corrected.VerificationStatus);
    }

    [Fact]
    public void Only_approved_passed_inspections_within_their_validity_count()
    {
        var vehicle = Owned();
        var draft = vehicle.RecordInspection(Inspection("KD-1"), null, OwnerUser, Now);
        Assert.Null(vehicle.CurrentInspection);
        Assert.False(draft.IsValidAt(Now));

        vehicle.SubmitInspection(draft.Id, Now);
        Assert.False(draft.IsValidAt(Now));
        Fails(() => vehicle.SubmitInspection(draft.Id, Now), "Inspection.NotDraft");

        vehicle.ApproveInspection(draft.Id, PlatformOperator, Now);
        Assert.True(draft.IsValidAt(Now));
        Assert.False(draft.IsValidAt(draft.ExpiresAt!.Value));
        Assert.False(draft.IsValidAt(draft.ValidFrom!.Value.AddTicks(-1)));
        Fails(() => vehicle.ApproveInspection(draft.Id, PlatformOperator, Now), "Inspection.NotPending");
    }

    [Fact]
    public void A_newer_failed_inspection_replaces_a_passed_one_as_current()
    {
        var vehicle = Owned();
        ApprovedInspection(vehicle, Inspection("KD-1", Now.AddDays(-20)));
        var failed = ApprovedInspection(vehicle, Inspection("KD-2", Now.AddDays(-1), InspectionStatus.Failed));

        Assert.Same(failed, vehicle.CurrentInspection);
        Assert.False(vehicle.CurrentInspection!.IsValidAt(Now));
    }
}
