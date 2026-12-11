using BuildingBlocks.Domain;
using Drivers.Domain.Assignments;
using Drivers.Domain.Common;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class AssignmentTests
{
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Dispatcher = Guid.CreateVersion7();

    private static DriverVehicleAssignment Assign(Guid driverId, Guid vehicleId, AssignmentType type, DateOnly start, DateOnly? end, params DriverVehicleAssignment[] existing) =>
        DriverVehicleAssignment.Assign(driverId, vehicleId, PartyType.Organization, Org, type, start, end, Dispatcher, Now, existing, existing);

    [Fact]
    public void A_driver_drives_one_vehicle_at_a_time()
    {
        var driver = Guid.CreateVersion7();
        var first = Assign(driver, Guid.CreateVersion7(), AssignmentType.Primary, Today, Today.AddDays(9));

        Assert.Equal("Assignment.DriverAlreadyAssigned",
            Assert.Throws<DomainException>(() => Assign(driver, Guid.CreateVersion7(), AssignmentType.CoDriver, Today.AddDays(9), null, first)).Code);
        var later = Assign(driver, Guid.CreateVersion7(), AssignmentType.Primary, Today.AddDays(10), null, first);
        Assert.Equal(AssignmentStatus.Active, later.Status);
    }

    [Fact]
    public void A_vehicle_has_one_primary_driver_but_any_number_of_co_drivers()
    {
        var vehicle = Guid.CreateVersion7();
        var primary = Assign(Guid.CreateVersion7(), vehicle, AssignmentType.Primary, Today, null);

        Assert.Equal("Assignment.VehicleHasPrimaryDriver",
            Assert.Throws<DomainException>(() => Assign(Guid.CreateVersion7(), vehicle, AssignmentType.Primary, Today.AddDays(30), null, primary)).Code);
        var co1 = Assign(Guid.CreateVersion7(), vehicle, AssignmentType.CoDriver, Today, null, primary);
        var co2 = Assign(Guid.CreateVersion7(), vehicle, AssignmentType.CoDriver, Today, null, primary, co1);
        Assert.Equal(AssignmentType.CoDriver, co2.AssignmentType);
    }

    [Fact]
    public void Ended_assignments_no_longer_conflict()
    {
        var vehicle = Guid.CreateVersion7();
        var driver = Guid.CreateVersion7();
        var primary = Assign(driver, vehicle, AssignmentType.Primary, Today, null);
        Assert.True(primary.End("Shift change.", Dispatcher, Now));

        Assert.Equal(AssignmentStatus.Ended, primary.Status);
        Assert.Equal(Today, primary.EndDate);
        var next = Assign(driver, vehicle, AssignmentType.Primary, Today.AddDays(1), null, primary);
        Assert.Equal(AssignmentStatus.Active, next.Status);
    }

    [Fact]
    public void Periods_are_validated()
    {
        Assert.Equal("Assignment.StartInPast", Assert.Throws<DomainException>(() => Assign(Guid.CreateVersion7(), Guid.CreateVersion7(), AssignmentType.Primary, Today.AddDays(-1), null)).Code);
        Assert.Equal("Assignment.DatesInvalid", Assert.Throws<DomainException>(() => Assign(Guid.CreateVersion7(), Guid.CreateVersion7(), AssignmentType.Primary, Today.AddDays(2), Today.AddDays(1))).Code);
    }

    [Fact]
    public void Ending_a_future_assignment_cancels_it_and_ending_twice_does_nothing()
    {
        var assignment = Assign(Guid.CreateVersion7(), Guid.CreateVersion7(), AssignmentType.Primary, Today.AddDays(5), null);
        Assert.True(assignment.End(null, Dispatcher, Now));
        Assert.Equal(AssignmentStatus.Cancelled, assignment.Status);
        Assert.Null(assignment.EndDate);
        Assert.False(assignment.End(null, Dispatcher, Now));
    }

    [Fact]
    public void An_assignment_past_its_end_date_reads_as_ended()
    {
        var assignment = Assign(Guid.CreateVersion7(), Guid.CreateVersion7(), AssignmentType.Primary, Today, Today.AddDays(2));
        Assert.True(assignment.IsInEffectOn(Today.AddDays(2)));
        Assert.Equal(AssignmentStatus.Ended, assignment.StatusOn(Today.AddDays(3)));
        Assert.False(assignment.End(null, Dispatcher, Now.AddDays(3)));
    }

    [Fact]
    public void Assignment_locks_always_register_a_change()
    {
        var lockRow = ConcurrencyLock.Create(ConcurrencyLockScope.Vehicle, Guid.CreateVersion7(), Now);
        lockRow.Touch(Now);
        Assert.True(lockRow.UpdatedAt > Now);
    }
}
