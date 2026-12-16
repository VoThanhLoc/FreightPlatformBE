using Vehicles.Domain.Audit;

namespace Vehicles.Application.Agreements;

/// <summary>
/// The audit actions that make up an operating agreement's history. Each is written with the agreement id as
/// <see cref="VehicleAuditEntry.TargetResourceId"/> (create, submit, verify, reject, terminate, including terminations by
/// decommissioning). Other entries of the vehicle, such as its status changes, are never part of an agreement's history.
/// </summary>
public static class AgreementHistory
{
    public static readonly IReadOnlyList<VehicleAuditAction> Actions =
    [
        VehicleAuditAction.AgreementCreated,
        VehicleAuditAction.AgreementSubmitted,
        VehicleAuditAction.AgreementVerified,
        VehicleAuditAction.AgreementRejected,
        VehicleAuditAction.AgreementTerminated,
    ];
}
