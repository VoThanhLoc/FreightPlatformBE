using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;

namespace Vehicles.Application.Inspections;

public sealed record RecordInspectionCommand(Guid VehicleId, string? InspectionNumber, string? InspectionCenter, DateTimeOffset InspectedAt, string? Status, DateTimeOffset? ValidFrom, DateTimeOffset? ExpiresAt, Guid? DocumentId);

/// <param name="IsCurrentlyValid">Approved, passed and within its validity now.</param>
public sealed record InspectionDto(
    Guid Id,
    Guid VehicleId,
    string InspectionNumber,
    string? InspectionCenter,
    DateTimeOffset InspectedAt,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ExpiresAt,
    string Status,
    Guid? DocumentId,
    string VerificationStatus,
    bool IsCurrentlyValid,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? VerifiedAt,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static InspectionDto From(VehicleInspection inspection, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        return new InspectionDto(
            inspection.Id, inspection.VehicleId, inspection.InspectionNumber, inspection.InspectionCenter, inspection.InspectedAt, inspection.ValidFrom,
            inspection.ExpiresAt, EnumCode.ToCode(inspection.Status), inspection.DocumentId, EnumCode.ToCode(inspection.VerificationStatus),
            inspection.IsValidAt(now), inspection.SubmittedAt, inspection.VerifiedAt, inspection.VerifiedByUserId, inspection.RejectionReason,
            inspection.CreatedAt, inspection.UpdatedAt);
    }
}

/// <summary>The vehicle's current (latest approved) inspection and whether it is valid now.</summary>
/// <param name="DaysUntilExpiry">Whole days until expiry when valid; null otherwise.</param>
public sealed record CurrentInspectionDto(InspectionDto Inspection, bool IsValid, int? DaysUntilExpiry);
