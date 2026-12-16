using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;

namespace Vehicles.Application.Agreements;

/// <param name="OperatorType">Omitted for <c>OWNER_OPERATED</c> (the operator is the verified owner).</param>
public sealed record CreateAgreementCommand(Guid VehicleId, string? AgreementType, string? OperatorType, Guid? OperatorUserId, Guid? OperatorOrganizationId, DateOnly StartDate, DateOnly? EndDate, Guid? AgreementDocumentId);

/// <param name="Status">The status as of today (an active agreement past its end date is <c>EXPIRED</c>).</param>
/// <param name="VerifiedByUserId">The platform reviewer who decided it: set when verified (<c>ACTIVE</c>) and when rejected.</param>
/// <param name="TerminatedByUserId">The user who terminated it, also by decommissioning the vehicle; null otherwise (never set by expiry).</param>
/// <param name="CreatedByUserId">The user who created the draft.</param>
/// <param name="LicensePlate">Set in cross-vehicle listings.</param>
public sealed record AgreementDto(
    Guid Id,
    Guid VehicleId,
    string OwnerType,
    Guid? OwnerUserId,
    Guid? OwnerOrganizationId,
    string OperatorType,
    Guid? OperatorUserId,
    Guid? OperatorOrganizationId,
    string AgreementType,
    bool ExclusiveRights,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    Guid? AgreementDocumentId,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? VerifiedAt,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset? TerminatedAt,
    Guid? TerminatedByUserId,
    string? TerminationReason,
    Guid CreatedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? VehicleCode = null,
    string? LicensePlate = null)
{
    /// <summary>
    /// Whether the <b>current caller</b> can terminate this agreement now (<see cref="Access.AgreementTermination.CanTerminate"/>):
    /// computed per request, for clients to decide whether to offer the action. Informational only: the terminate
    /// endpoint re-checks everything.
    /// </summary>
    public bool CanTerminate { get; init; }

    /// <param name="canTerminate">From <see cref="Access.AgreementTermination.CanTerminate"/> for the caller; required so no response omits it.</param>
    public static AgreementDto From(VehicleOperatingAgreement agreement, DateOnly today, bool canTerminate, string? vehicleCode = null, string? licensePlate = null)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        return new AgreementDto(
            agreement.Id, agreement.VehicleId, EnumCode.ToCode(agreement.OwnerType), agreement.OwnerUserId, agreement.OwnerOrganizationId,
            EnumCode.ToCode(agreement.OperatorType), agreement.OperatorUserId, agreement.OperatorOrganizationId, EnumCode.ToCode(agreement.AgreementType),
            AgreementRights.IsExclusive(agreement.AgreementType), agreement.StartDate, agreement.EndDate, EnumCode.ToCode(agreement.StatusOn(today)),
            agreement.AgreementDocumentId, agreement.SubmittedAt, agreement.VerifiedAt, agreement.VerifiedByUserId, agreement.RejectionReason,
            agreement.TerminatedAt, agreement.TerminatedByUserId, agreement.TerminationReason, agreement.CreatedByUserId, agreement.CreatedAt,
            agreement.UpdatedAt, vehicleCode, licensePlate)
        {
            CanTerminate = canTerminate,
        };
    }
}
