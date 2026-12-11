namespace Drivers.Domain.Assignments;

/// <summary>Codes <c>ACTIVE</c>, <c>ENDED</c>, <c>CANCELLED</c> (ended before it started).</summary>
public enum AssignmentStatus
{
    Active = 1,
    Ended = 2,
    Cancelled = 3,
}
