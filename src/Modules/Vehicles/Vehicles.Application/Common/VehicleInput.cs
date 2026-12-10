using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Domain.Common;
using Vehicles.Domain.Documents;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Common;

/// <summary>Parsing and validation of client input shared by the use cases.</summary>
internal static class VehicleInput
{
    public static bool TryParseOptional<TEnum>(string? code, out TEnum? value)
        where TEnum : struct, Enum
    {
        value = null;
        if (string.IsNullOrWhiteSpace(code))
        {
            return true;
        }

        if (!EnumCode.TryParse<TEnum>(code, out var parsed))
        {
            return false;
        }

        value = parsed;
        return true;
    }

    /// <summary>Validates the classification against master data and the technical data.</summary>
    /// <param name="current">The vehicle being updated, or null for a new vehicle.</param>
    public static async Task<Result<(VehicleClassification Classification, VehicleSpecification Specification)>> ParseAsync(
        VehicleSpecificationInput input, IVehicleMasterData masterData, Vehicle? current, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(masterData);
        if (!TryParseOptional<TrailerType>(input.TrailerType, out var trailerType)
            || !TryParseOptional<TransmissionType>(input.TransmissionType, out var transmission)
            || !TryParseOptional<SpecialVehicleType>(input.SpecialVehicleType, out var special))
        {
            return Failure(Error.Validation("Vehicle.CodeInvalid", "Trailer type must be SEMI_TRAILER, FULL_TRAILER or OTHER; transmission MANUAL, AUTOMATIC or AUTOMATED_MANUAL; special vehicle type OVERSIZE_OVERWEIGHT, HAZARDOUS_GOODS, VEHICLE_CARRIER, LIVESTOCK or OTHER."));
        }

        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        var typeCode = MasterDataCode.Normalize(input.VehicleType);
        var vehicleType = types.FirstOrDefault(t => t.Code == typeCode);
        if (vehicleType is null)
        {
            return Failure(VehicleErrors.VehicleTypeUnknown);
        }

        VehicleBodyType? bodyType = null;
        if (!string.IsNullOrWhiteSpace(input.BodyType))
        {
            var bodyCode = MasterDataCode.Normalize(input.BodyType);
            bodyType = bodies.FirstOrDefault(b => b.Code == bodyCode);
            if (bodyType is null)
            {
                return Failure(VehicleErrors.BodyTypeUnknown);
            }
        }

        if (!VehicleClassification.TryCreate(vehicleType, bodyType, input.HasTrailer, current is null ? null : (current.VehicleTypeId, current.VehicleBodyTypeId), out var classification, out var classificationFailure))
        {
            return Failure(VehicleErrors.Validation(classificationFailure));
        }

        if (!VehicleSpecification.TryCreate(
                input.Manufacturer, input.Model, input.ManufactureYear, input.Color, input.DesignGrossWeight, input.PayloadCapacity,
                input.Length, input.Width, input.Height, input.Volume, input.HasTrailer, trailerType, input.TrailerGrossWeight,
                transmission, special, now.UtcDateTime.Year, out var specification, out var failure))
        {
            return Failure(VehicleErrors.Validation(failure));
        }

        return Result.Success((classification, specification));
    }

    /// <summary>A USER or ORGANIZATION reference with exactly the matching id.</summary>
    public static Result<PartyReference> ParseParty(string? type, Guid? userId, Guid? organizationId)
    {
        if (!EnumCode.TryParse<PartyType>(type, out var partyType))
        {
            return Result.Failure<PartyReference>(VehicleErrors.PartyTypeInvalid);
        }

        return partyType switch
        {
            PartyType.User when userId is { } id && id != Guid.Empty && organizationId is null => Result.Success(PartyReference.User(id)),
            PartyType.Organization when organizationId is { } id && id != Guid.Empty && userId is null => Result.Success(PartyReference.Organization(id)),
            _ => Result.Failure<PartyReference>(VehicleErrors.PartyTypeInvalid),
        };
    }

    /// <summary>
    /// A referenced document must belong to the same vehicle, have one of <paramref name="allowedTypes"/> and not be
    /// rejected or archived. Null when no document is referenced or it is usable.
    /// </summary>
    public static async Task<Error?> CheckDocumentAsync(IVehicleDocumentRepository documents, Guid vehicleId, Guid? documentId, IReadOnlyCollection<VehicleDocumentType> allowedTypes, CancellationToken cancellationToken)
    {
        if (documentId is not { } id)
        {
            return null;
        }

        var document = await documents.GetAsync(vehicleId, id, cancellationToken);
        return document is null || !allowedTypes.Contains(document.DocumentType) || document.Status is VehicleDocumentStatus.Rejected or VehicleDocumentStatus.Archived
            ? VehicleErrors.DocumentNotUsable
            : null;
    }

    private static Result<(VehicleClassification, VehicleSpecification)> Failure(Error error) =>
        Result.Failure<(VehicleClassification, VehicleSpecification)>(error);
}
