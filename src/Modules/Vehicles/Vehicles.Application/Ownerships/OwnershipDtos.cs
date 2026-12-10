using Vehicles.Domain.Common;
using Vehicles.Domain.Ownerships;

namespace Vehicles.Application.Ownerships;

public sealed record ClaimOwnershipCommand(Guid VehicleId, DateOnly OwnershipStartDate, Guid? SupportingDocumentId);

public sealed record TransferOwnershipCommand(Guid VehicleId, string? NewOwnerType, Guid? NewOwnerUserId, Guid? NewOwnerOrganizationId, DateOnly TransferDate, Guid? SupportingDocumentId);

public sealed record OwnershipDto(
    Guid Id,
    Guid VehicleId,
    string OwnerType,
    Guid? OwnerUserId,
    Guid? OwnerOrganizationId,
    string ClaimType,
    DateOnly OwnershipStartDate,
    DateOnly? OwnershipEndDate,
    string Status,
    Guid? SupportingDocumentId,
    Guid RequestedByUserId,
    DateTimeOffset? VerifiedAt,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static OwnershipDto From(VehicleOwnership ownership)
    {
        ArgumentNullException.ThrowIfNull(ownership);
        return new OwnershipDto(
            ownership.Id, ownership.VehicleId, EnumCode.ToCode(ownership.OwnerType), ownership.OwnerUserId, ownership.OwnerOrganizationId,
            EnumCode.ToCode(ownership.ClaimType), ownership.OwnershipStartDate, ownership.OwnershipEndDate, EnumCode.ToCode(ownership.Status),
            ownership.SupportingDocumentId, ownership.RequestedByUserId, ownership.VerifiedAt, ownership.VerifiedByUserId, ownership.RejectionReason,
            ownership.CreatedAt, ownership.UpdatedAt);
    }
}
