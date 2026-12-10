using BuildingBlocks.Application.Results;
using Vehicles.Application.Abstractions;
using Vehicles.Application.Common;
using Vehicles.Contracts;
using Vehicles.Domain.Common;
using Vehicles.Domain.Eligibility;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;

namespace Vehicles.Application.Eligibility;

/// <summary>Turns contract requirements into domain requirements and runs <see cref="VehicleEligibilityPolicy"/>.</summary>
public sealed class EligibilityEvaluator(IVehicleMasterData masterData)
{
    public async Task<Result<VehicleEligibilityResult>> EvaluateAsync(Vehicle vehicle, VehicleRequirements requirements, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        ArgumentNullException.ThrowIfNull(requirements);
        var (types, bodies) = await masterData.GetAllAsync(cancellationToken);

        var parsed = Parse(requirements, types, bodies);
        if (parsed.IsFailure)
        {
            return Result.Failure<VehicleEligibilityResult>(parsed.Error);
        }

        var vehicleType = types.Single(t => t.Id == vehicle.VehicleTypeId);
        var bodyType = vehicle.VehicleBodyTypeId is { } bodyId ? bodies.Single(b => b.Id == bodyId) : null;
        var assessment = VehicleEligibilityPolicy.Evaluate(vehicle, vehicleType, bodyType, parsed.Value, now);
        return Result.Success(new VehicleEligibilityResult(
            vehicle.Id,
            EnumCode.ToCode(assessment.Outcome),
            assessment.Reasons.Select(r => new VehicleEligibilityReason(r.Code, EnumCode.ToCode(r.Severity), r.Message)).ToList(),
            now));
    }

    private static Result<EligibilityRequirements> Parse(VehicleRequirements input, IReadOnlyList<VehicleType> types, IReadOnlyList<VehicleBodyType> bodies)
    {
        var typeCodes = (input.VehicleTypeCodes ?? []).Select(MasterDataCode.Normalize).ToList();
        if (typeCodes.Any(code => code is null || types.All(t => t.Code != code)))
        {
            return Result.Failure<EligibilityRequirements>(VehicleErrors.VehicleTypeUnknown);
        }

        var bodyCodes = (input.BodyTypeCodes ?? []).Select(MasterDataCode.Normalize).ToList();
        if (bodyCodes.Any(code => code is null || bodies.All(b => b.Code != code)))
        {
            return Result.Failure<EligibilityRequirements>(VehicleErrors.BodyTypeUnknown);
        }

        var trailerTypes = new HashSet<TrailerType>();
        foreach (var code in input.TrailerTypes ?? [])
        {
            if (!EnumCode.TryParse<TrailerType>(code, out var trailerType))
            {
                return Result.Failure<EligibilityRequirements>(Error.Validation("Eligibility.TrailerTypeInvalid", "Trailer types must be SEMI_TRAILER, FULL_TRAILER or OTHER."));
            }

            trailerTypes.Add(trailerType);
        }

        if (!VehicleInput.TryParseOptional<SpecialVehicleType>(input.RequiredSpecialVehicleType, out var special))
        {
            return Result.Failure<EligibilityRequirements>(Error.Validation("Eligibility.SpecialVehicleTypeInvalid", "The special vehicle type is not valid."));
        }

        if (input.MinPayloadCapacity < 0 || input.MaxGrossWeight <= 0 || input.MinVolume < 0)
        {
            return Result.Failure<EligibilityRequirements>(Error.Validation("Eligibility.RequirementInvalid", "Capacity, weight and volume requirements cannot be negative."));
        }

        PartyReference? operatorParty = null;
        if (input.OperatorType is not null || input.OperatorId is not null)
        {
            if (!EnumCode.TryParse<PartyType>(input.OperatorType, out var operatorType) || input.OperatorId is not { } operatorId || operatorId == Guid.Empty)
            {
                return Result.Failure<EligibilityRequirements>(VehicleErrors.PartyTypeInvalid);
            }

            operatorParty = PartyReference.Create(operatorType, operatorId);
        }

        return Result.Success(new EligibilityRequirements
        {
            VehicleTypeCodes = typeCodes.OfType<string>().ToHashSet(StringComparer.Ordinal),
            BodyTypeCodes = bodyCodes.OfType<string>().ToHashSet(StringComparer.Ordinal),
            MinPayloadCapacity = input.MinPayloadCapacity,
            MaxGrossWeight = input.MaxGrossWeight,
            MinVolume = input.MinVolume,
            RequiresTrailer = input.RequiresTrailer,
            TrailerTypes = trailerTypes,
            RequiredSpecialVehicleType = special,
            Operator = operatorParty,
        });
    }
}
