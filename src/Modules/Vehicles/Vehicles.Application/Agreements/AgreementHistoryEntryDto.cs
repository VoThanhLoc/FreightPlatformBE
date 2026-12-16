using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Agreements;

/// <summary>
/// One recorded event in an agreement's history. Only what the audit entry recorded: facts such as the rejection reason
/// or expiry stay on the agreement itself. The raw audit details are never exposed.
/// </summary>
/// <param name="Action">The audit action code, for example <c>AGREEMENT_SUBMITTED</c>.</param>
/// <param name="ActorUserId">The user who performed the action.</param>
/// <param name="Reason">The termination reason as recorded, for <c>AGREEMENT_TERMINATED</c> only; otherwise null.</param>
public sealed record AgreementHistoryEntryDto(Guid Id, string Action, DateTimeOffset OccurredAt, Guid ActorUserId, string? Reason)
{
    public static AgreementHistoryEntryDto From(VehicleAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new(
            entry.Id,
            EnumCode.ToCode(entry.Action),
            entry.OccurredAt,
            entry.ActorUserId,
            entry.Action == VehicleAuditAction.AgreementTerminated ? entry.Details : null);
    }
}
