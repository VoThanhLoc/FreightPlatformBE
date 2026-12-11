using BuildingBlocks.Application.Abstractions;
using Vehicles.Application.Abstractions;
using Vehicles.Contracts;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Eligibility;

/// <summary>Implements the public <see cref="IVehicleDirectory"/> for other modules (no caller authorization; see the contract).</summary>
internal sealed class VehicleDirectory(IVehicleRepository vehicles, IVehicleMasterData masterData, IDateTimeProvider clock) : IVehicleDirectory
{
    public async Task<VehicleFacts?> GetVehicleFactsAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var vehicle = await vehicles.GetAggregateAsync(vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return null;
        }

        var (types, _) = await masterData.GetAllAsync(cancellationToken);
        var typeCode = types.Single(t => t.Id == vehicle.VehicleTypeId).Code;
        var today = Text.UtcDate(clock.UtcNow);
        return new VehicleFacts(
            vehicle.Id,
            typeCode,
            EnumCode.ToCode(vehicle.Status),
            vehicle.DesignGrossWeight,
            vehicle.HasTrailer,
            vehicle.TrailerType is { } trailer ? EnumCode.ToCode(trailer) : null,
            vehicle.TrailerGrossWeight,
            vehicle.SpecialVehicleType is { } special ? EnumCode.ToCode(special) : null,
            vehicle.VerifiedOwnership is { } ownership ? Party(ownership.Owner) : null,
            vehicle.AuthorizedAgreementsOn(today).Select(a => Party(a.Operator)).Distinct().ToList());
    }

    private static VehicleParty Party(PartyReference party) => new(EnumCode.ToCode(party.Type), party.Id);
}
