using Vehicles.Domain.Common;
using Vehicles.Domain.Inspections;
using Vehicles.Domain.MasterData;
using Vehicles.Domain.Vehicles;

namespace Vehicles.UnitTests.Support;

/// <summary>Master data shaped like the seeded data, and helpers that build vehicles in a given state.</summary>
internal static class VehicleBuilder
{
    public static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Today = new(2026, 12, 1);

    public static readonly VehicleBodyType Box = VehicleBodyType.Create(Guid.CreateVersion7(), "BOX", "Box");

    public static readonly VehicleBodyType Flatbed = VehicleBodyType.Create(Guid.CreateVersion7(), "FLATBED", "Flatbed");

    public static readonly VehicleBodyType RetiredBody = VehicleBodyType.Create(Guid.CreateVersion7(), "RETIRED", "Retired", isActive: false);

    public static readonly VehicleType Truck = VehicleType.Create(Guid.CreateVersion7(), "TRUCK", "Truck", requiresBodyType: true, supportsTrailer: true, [Box.Id, Flatbed.Id, RetiredBody.Id]);

    public static readonly VehicleType Tractor = VehicleType.Create(Guid.CreateVersion7(), "TRACTOR", "Tractor", requiresBodyType: false, supportsTrailer: true, []);

    public static readonly VehicleType Van = VehicleType.Create(Guid.CreateVersion7(), "VAN", "Van", requiresBodyType: true, supportsTrailer: false, [Box.Id]);

    public static readonly Guid OwnerUser = Guid.CreateVersion7();

    public static readonly Guid Operator = Guid.CreateVersion7();

    public static readonly Guid PlatformOperator = Guid.CreateVersion7();

    public static VehicleSpecification Spec(decimal gross = 15_000m, decimal payload = 8_000m, decimal? volume = 40m, bool hasTrailer = false, TrailerType? trailerType = null, decimal? trailerGross = null, SpecialVehicleType? special = null)
    {
        Assert.True(
            VehicleSpecification.TryCreate("Hino", "500", 2022, "White", gross, payload, 9.5m, 2.5m, 3.2m, volume, hasTrailer, trailerType, trailerGross, TransmissionType.Manual, special, 2026, out var spec, out var failure),
            failure?.Code);
        return spec;
    }

    public static VehicleClassification Classify(VehicleType type, VehicleBodyType? body, bool hasTrailer = false)
    {
        Assert.True(VehicleClassification.TryCreate(type, body, hasTrailer, null, out var classification, out var failure), failure?.Code);
        return classification;
    }

    /// <summary>A truck registered (claim pending) by <see cref="OwnerUser"/>.</summary>
    public static Vehicle Registered(PartyReference? claimant = null, VehicleSpecification? spec = null, string plate = "51C-123.45") =>
        Vehicle.Register(plate, Classify(Truck, Box, spec?.HasTrailer ?? false), spec ?? Spec(), claimant ?? PartyReference.User(OwnerUser), Today.AddYears(-1), OwnerUser, Now);

    /// <summary>A registered vehicle whose registration claim a platform operator verified.</summary>
    public static Vehicle Owned(PartyReference? owner = null, VehicleSpecification? spec = null)
    {
        var vehicle = Registered(owner, spec);
        vehicle.VerifyOwnership(vehicle.PendingOwnershipClaim!.Id, PlatformOperator, Now);
        return vehicle;
    }

    public static InspectionDetails Inspection(string number = "KD-0001", DateTimeOffset? inspectedAt = null, InspectionStatus status = InspectionStatus.Passed, DateTimeOffset? validFrom = null, DateTimeOffset? expiresAt = null)
    {
        var inspected = inspectedAt ?? Now.AddDays(-10);
        DateTimeOffset? from = status == InspectionStatus.Passed ? validFrom ?? inspected : null;
        DateTimeOffset? expires = status == InspectionStatus.Passed ? expiresAt ?? inspected.AddMonths(6) : null;
        Assert.True(InspectionDetails.TryCreate(number, "Centre 50-05V", inspected, status, from, expires, Now, out var details, out var failure), failure?.Code);
        return details;
    }

    /// <summary>Records, submits and approves an inspection.</summary>
    public static VehicleInspection ApprovedInspection(Vehicle vehicle, InspectionDetails details)
    {
        var inspection = vehicle.RecordInspection(details, null, OwnerUser, Now);
        vehicle.SubmitInspection(inspection.Id, Now);
        return vehicle.ApproveInspection(inspection.Id, PlatformOperator, Now);
    }

    /// <summary>A fully eligible vehicle: verified owner, an active lease to <see cref="Operator"/>, a valid approved inspection.</summary>
    public static Vehicle Eligible(VehicleSpecification? spec = null)
    {
        var vehicle = Owned(spec: spec);
        var agreement = vehicle.CreateOperatingAgreement(PartyReference.User(Operator), Vehicles.Domain.Agreements.AgreementType.Lease, Today.AddDays(-30), null, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        vehicle.VerifyOperatingAgreement(agreement.Id, PlatformOperator, Now);
        ApprovedInspection(vehicle, Inspection());
        return vehicle;
    }

    public static T Throws<T>(Action action, string code)
        where T : BuildingBlocks.Domain.DomainException
    {
        var exception = Assert.Throws<T>(action);
        Assert.Equal(code, exception.Code);
        return exception;
    }

    public static void Fails(Action action, string code) => Throws<BuildingBlocks.Domain.DomainException>(action, code);
}
