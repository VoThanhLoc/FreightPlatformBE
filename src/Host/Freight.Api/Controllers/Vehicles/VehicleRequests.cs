using System.ComponentModel.DataAnnotations;
using Vehicles.Application.Common;
using Vehicles.Contracts;

namespace Freight.Api.Controllers.Vehicles;

// Transport-level validation (presence and size caps). Business validation (plate format, specification consistency,
// master-data compatibility, party existence, authorization) is done by the Vehicles use cases. The acting user always
// comes from the access token; verification fields (VerifiedAt, VerifiedByUserId) are never accepted from a client.

public sealed record VehicleSpecificationRequest(
    [Required, StringLength(40)] string? VehicleType,
    [StringLength(40)] string? BodyType,
    [StringLength(100)] string? Manufacturer,
    [StringLength(100)] string? Model,
    int? ManufactureYear,
    [StringLength(50)] string? Color,
    [Required] decimal? DesignGrossWeight,
    [Required] decimal? PayloadCapacity,
    [Required] decimal? Length,
    [Required] decimal? Width,
    [Required] decimal? Height,
    decimal? Volume,
    bool HasTrailer,
    [StringLength(40)] string? TrailerType,
    decimal? TrailerGrossWeight,
    [StringLength(40)] string? TransmissionType,
    [StringLength(40)] string? SpecialVehicleType)
{
    public VehicleSpecificationInput ToInput() =>
        new(VehicleType, BodyType, Manufacturer, Model, ManufactureYear, Color, DesignGrossWeight!.Value, PayloadCapacity!.Value,
            Length!.Value, Width!.Value, Height!.Value, Volume, HasTrailer, TrailerType, TrailerGrossWeight, TransmissionType, SpecialVehicleType);
}

/// <param name="OwnerType"><c>USER</c> (the caller) or <c>ORGANIZATION</c> (one where the caller holds VEHICLES.OWNERSHIP.MANAGE).</param>
public sealed record RegisterVehicleRequest(
    [Required, StringLength(20)] string? LicensePlate,
    [Required] VehicleSpecificationRequest? Specification,
    [Required, StringLength(40)] string? OwnerType,
    Guid? OwnerOrganizationId,
    [Required] DateOnly? OwnershipStartDate);

public sealed record UpdateVehicleRequest([Required] VehicleSpecificationRequest? Specification);

public sealed record ChangeVehicleStatusRequest([Required, StringLength(40)] string? Status);

public sealed record ClaimOwnershipRequest([Required] DateOnly? OwnershipStartDate, Guid? SupportingDocumentId);

public sealed record TransferOwnershipRequest(
    [Required, StringLength(40)] string? NewOwnerType,
    Guid? NewOwnerUserId,
    Guid? NewOwnerOrganizationId,
    [Required] DateOnly? TransferDate,
    Guid? SupportingDocumentId);

/// <param name="OperatorType">Omit (with both operator ids) for <c>OWNER_OPERATED</c>: the operator is the verified owner.</param>
public sealed record CreateOperatingAgreementRequest(
    [Required, StringLength(40)] string? AgreementType,
    [StringLength(40)] string? OperatorType,
    Guid? OperatorUserId,
    Guid? OperatorOrganizationId,
    [Required] DateOnly? StartDate,
    DateOnly? EndDate,
    Guid? AgreementDocumentId);

public sealed record ReasonRequest([StringLength(500)] string? Reason);

public sealed record RegisterVehicleDocumentRequest(
    [Required, StringLength(40)] string? DocumentType,
    [Required, StringLength(255)] string? OriginalFileName,
    [Required, StringLength(100)] string? ContentType,
    [Required] long? FileSize,
    DateOnly? IssuedAt,
    DateOnly? ExpiresAt);

public sealed record RecordInspectionRequest(
    [Required, StringLength(50)] string? InspectionNumber,
    [StringLength(200)] string? InspectionCenter,
    [Required] DateTimeOffset? InspectedAt,
    [Required, StringLength(40)] string? Status,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ExpiresAt,
    Guid? DocumentId);

public sealed record EligibilityCheckRequest(
    [MaxLength(20)] IReadOnlyList<string>? VehicleTypeCodes,
    [MaxLength(20)] IReadOnlyList<string>? BodyTypeCodes,
    decimal? MinPayloadCapacity,
    decimal? MaxGrossWeight,
    decimal? MinVolume,
    bool RequiresTrailer,
    [MaxLength(5)] IReadOnlyList<string>? TrailerTypes,
    [StringLength(40)] string? RequiredSpecialVehicleType,
    [StringLength(40)] string? OperatorType,
    Guid? OperatorId)
{
    public VehicleRequirements ToRequirements() =>
        new(VehicleTypeCodes, BodyTypeCodes, MinPayloadCapacity, MaxGrossWeight, MinVolume, RequiresTrailer, TrailerTypes, RequiredSpecialVehicleType, OperatorType, OperatorId);
}
