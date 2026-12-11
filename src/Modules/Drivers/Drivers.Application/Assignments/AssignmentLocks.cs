using Drivers.Application.Abstractions;
using Drivers.Application.Common;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;

namespace Drivers.Application.Assignments;

/// <summary>Serialization of assignment changes and the automatic ending of assignments.</summary>
internal static class AssignmentLocks
{
    /// <summary>Touches the driver's and the vehicle's lock rows; call it before loading anything the assignment decision reads.</summary>
    public static async Task LockDriverAndVehicleAsync(IConcurrencyLockRepository locks, Guid driverId, Guid vehicleId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await ConcurrencyLocks.TouchAsync(locks, ConcurrencyLockScope.Driver, driverId, now, cancellationToken);
        await ConcurrencyLocks.TouchAsync(locks, ConcurrencyLockScope.Vehicle, vehicleId, now, cancellationToken);
    }

    /// <summary>
    /// Ends the driver's assignments that are still active and match <paramref name="predicate"/> (a driver who stops
    /// driving, is suspended, or leaves the organization that assigned them). Returns how many were ended.
    /// <para>
    /// The driver's lock row is touched first and always, even when nothing is ended: an assignment being created
    /// concurrently (which read the driver while the affiliation was still open, or the driver still active) then either
    /// is seen here and ended, or fails its own commit on the lock with 409. Without this, both commits succeed and an
    /// assignment survives for a driver who may no longer hold it.
    /// </para>
    /// </summary>
    public static async Task<int> EndForDriverAsync(
        IAssignmentRepository assignments, IConcurrencyLockRepository locks, IDriverAuditLog auditLog, Guid driverId, Func<DriverVehicleAssignment, bool> predicate,
        string reason, Guid actorUserId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await ConcurrencyLocks.TouchAsync(locks, ConcurrencyLockScope.Driver, driverId, now, cancellationToken);
        var ended = 0;
        foreach (var assignment in (await assignments.ListActiveForDriverAsync(driverId, cancellationToken)).Where(predicate))
        {
            if (assignment.End(reason, actorUserId, now))
            {
                auditLog.Add(DriverAuditEntry.Record(driverId, actorUserId, DriverAuditAction.AssignmentEnded, now, assignment.Id, reason));
                ended++;
            }
        }

        return ended;
    }
}
