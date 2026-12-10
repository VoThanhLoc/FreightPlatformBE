using System.Diagnostics.CodeAnalysis;
using Vehicles.Domain.Common;
using Vehicles.Domain.MasterData;

namespace Vehicles.Domain.Vehicles;

/// <summary>A vehicle type with a compatible body type (or none, when the type takes none), checked against master data.</summary>
public sealed record VehicleClassification
{
    private VehicleClassification(VehicleType vehicleType, VehicleBodyType? bodyType)
    {
        VehicleType = vehicleType;
        BodyType = bodyType;
    }

    public VehicleType VehicleType { get; }

    public VehicleBodyType? BodyType { get; }

    /// <param name="hasTrailer">Whether the specification declares a trailer: only types that support trailers may.</param>
    /// <param name="current">The vehicle's current classification ids: an inactive type or body type may be kept, never newly chosen.</param>
    public static bool TryCreate(
        VehicleType vehicleType,
        VehicleBodyType? bodyType,
        bool hasTrailer,
        (Guid VehicleTypeId, Guid? BodyTypeId)? current,
        [NotNullWhen(true)] out VehicleClassification? classification,
        [NotNullWhen(false)] out ValidationFailure? failure)
    {
        ArgumentNullException.ThrowIfNull(vehicleType);
        classification = null;

        if (!vehicleType.IsActive && current?.VehicleTypeId != vehicleType.Id)
        {
            failure = new("Vehicle.VehicleTypeInactive", "This vehicle type is no longer available.");
            return false;
        }

        if (bodyType is null)
        {
            if (vehicleType.RequiresBodyType)
            {
                failure = new("Vehicle.BodyTypeRequired", "This vehicle type requires a body type.");
                return false;
            }
        }
        else
        {
            if (vehicleType.CompatibleBodyTypes.Count == 0)
            {
                failure = new("Vehicle.BodyTypeNotAllowed", "This vehicle type has no cargo body; leave the body type empty.");
                return false;
            }

            if (!vehicleType.IsCompatibleWith(bodyType.Id))
            {
                failure = new("Vehicle.BodyTypeIncompatible", "This body type cannot be fitted to this vehicle type.");
                return false;
            }

            if (!bodyType.IsActive && current?.BodyTypeId != bodyType.Id)
            {
                failure = new("Vehicle.BodyTypeInactive", "This body type is no longer available.");
                return false;
            }
        }

        if (hasTrailer && !vehicleType.SupportsTrailer)
        {
            failure = new("Vehicle.TrailerNotSupported", "This vehicle type cannot be registered with a trailer.");
            return false;
        }

        classification = new VehicleClassification(vehicleType, bodyType);
        failure = null;
        return true;
    }
}
