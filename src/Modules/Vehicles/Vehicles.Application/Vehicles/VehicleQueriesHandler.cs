using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Domain.Common;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Vehicles;

public sealed class VehicleQueriesHandler(
    VehicleContextLoader loader,
    VehicleCallerResolver callers,
    IVehicleReadStore readStore,
    IVehicleMasterData masterData,
    IDateTimeProvider clock)
{
    /// <summary>The vehicle, for its managing party or an operator with an agreement in effect (VEHICLES.VEHICLE.READ).</summary>
    public async Task<Result<VehicleDto>> GetAsync(Guid vehicleId, CancellationToken cancellationToken)
    {
        var loaded = await loader.ForReadAsync(vehicleId, VehiclePermissions.VehicleRead, cancellationToken);
        if (loaded.IsFailure)
        {
            return Result.Failure<VehicleDto>(loaded.Error);
        }

        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        return Result.Success(VehicleDto.From(loaded.Value.Vehicle, types, bodies, loaded.Value.Access.ManagerCan(VehiclePermissions.VehicleRead)));
    }

    /// <summary>
    /// Vehicles the caller can read: managed by, or operated (agreement in effect) by, the caller or one of their
    /// organizations where they hold VEHICLES.VEHICLE.READ. Filters: status, licence plate prefix, vehicle and body type.
    /// </summary>
    public async Task<Result<PagedResult<VehicleSummaryDto>>> ListAsync(string? status, string? licensePlate, string? vehicleType, string? bodyType, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var paging = PageRequest.Create(page, pageSize);
        if (paging.IsFailure)
        {
            return Result.Failure<PagedResult<VehicleSummaryDto>>(paging.Error);
        }

        VehicleStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!EnumCode.TryParse<VehicleStatus>(status, out var parsed))
            {
                return Result.Failure<PagedResult<VehicleSummaryDto>>(VehicleErrors.StatusInvalid);
            }

            statusFilter = parsed;
        }

        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        Guid? typeId = null;
        Guid? bodyId = null;
        if (!string.IsNullOrWhiteSpace(vehicleType))
        {
            typeId = types.FirstOrDefault(t => t.Code == MasterDataCode.Normalize(vehicleType))?.Id;
            if (typeId is null)
            {
                return Result.Failure<PagedResult<VehicleSummaryDto>>(VehicleErrors.VehicleTypeUnknown);
            }
        }

        if (!string.IsNullOrWhiteSpace(bodyType))
        {
            bodyId = bodies.FirstOrDefault(b => b.Code == MasterDataCode.Normalize(bodyType))?.Id;
            if (bodyId is null)
            {
                return Result.Failure<PagedResult<VehicleSummaryDto>>(VehicleErrors.BodyTypeUnknown);
            }
        }

        var platePrefix = NormalizePlateSearch(licensePlate);
        if (licensePlate is not null && platePrefix is null)
        {
            return Result.Failure<PagedResult<VehicleSummaryDto>>(VehicleErrors.LicensePlateInvalid);
        }

        var caller = await callers.ResolveAsync(cancellationToken);
        var parties = caller.PartiesWith(VehiclePermissions.VehicleRead);
        var filter = new VehicleListFilter(Text.UtcDate(clock.UtcNow), statusFilter, platePrefix, typeId, bodyId);
        var result = await readStore.ListVehiclesAsync(parties, parties, filter, paging.Value, cancellationToken);
        return Result.Success(result.Map(item => new VehicleSummaryDto(
            item.Vehicle.Id, item.Vehicle.VehicleCode, item.Vehicle.LicensePlate, VehicleDto.TypeCode(types, item.Vehicle.VehicleTypeId),
            VehicleDto.BodyCode(bodies, item.Vehicle.VehicleBodyTypeId), EnumCode.ToCode(item.Vehicle.Status), VehicleDto.RelationCode(item.Managed), item.Vehicle.UpdatedAt)));
    }

    /// <summary>Configured vehicle and body types with their compatibility (any authenticated user).</summary>
    public async Task<VehicleMasterDataDto> GetMasterDataAsync(CancellationToken cancellationToken)
    {
        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);
        return new VehicleMasterDataDto(
            types.OrderBy(t => t.SortOrder).ThenBy(t => t.Code, StringComparer.Ordinal)
                .Select(t => new VehicleTypeDto(t.Code, t.Name, t.IsActive, t.RequiresBodyType, t.SupportsTrailer, t.CompatibleBodyTypes.Select(c => bodies.Single(b => b.Id == c.VehicleBodyTypeId).Code).Order(StringComparer.Ordinal).ToList()))
                .ToList(),
            bodies.OrderBy(b => b.SortOrder).ThenBy(b => b.Code, StringComparer.Ordinal).Select(b => new VehicleBodyTypeDto(b.Code, b.Name, b.IsActive)).ToList());
    }

    /// <summary>Upper-case letters and digits of a plate search (separators ignored), 1–12 characters; null otherwise.</summary>
    private static string? NormalizePlateSearch(string? input)
    {
        if (input is null)
        {
            return null;
        }

        var characters = input.Trim().ToUpperInvariant().Where(c => c is not (' ' or '-' or '.' or '_')).ToArray();
        return characters.Length is >= 1 and <= LicensePlateFormat.MaxLength && characters.All(char.IsAsciiLetterOrDigit) ? new string(characters) : null;
    }
}
