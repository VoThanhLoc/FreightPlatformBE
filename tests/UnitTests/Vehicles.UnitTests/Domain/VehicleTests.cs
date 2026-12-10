using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Ownerships;
using Vehicles.Domain.Vehicles;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class VehicleTests
{
    [Theory]
    [InlineData("51C-123.45", "51C12345")]
    [InlineData(" 51c 123 45 ", "51C12345")]
    [InlineData("29LD_12345", "29LD12345")]
    [InlineData("ab-1234", "AB1234")]
    public void License_plates_are_normalized(string input, string expected) =>
        Assert.Equal(expected, LicensePlateFormat.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("ABCDE")]
    [InlineData("A1")]
    [InlineData("51C-123.45-678-90")]
    [InlineData("51C/12345")]
    [InlineData("51Ç12345")]
    public void Invalid_license_plates_are_rejected(string? input) => Assert.Null(LicensePlateFormat.Normalize(input));

    [Theory]
    [InlineData(10_000, 12_000, "Vehicle.PayloadCapacityInvalid")]
    [InlineData(0, 0, "Vehicle.DesignGrossWeightInvalid")]
    [InlineData(10_000.001, 5_000, "Vehicle.DesignGrossWeightInvalid")]
    [InlineData(10_000, -1, "Vehicle.PayloadCapacityInvalid")]
    public void Inconsistent_weights_are_rejected(double gross, double payload, string code)
    {
        Assert.False(VehicleSpecification.TryCreate(null, null, null, null, (decimal)gross, (decimal)payload, 9m, 2.5m, 3m, null, false, null, null, null, null, 2026, out _, out var failure));
        Assert.Equal(code, failure.Code);
    }

    [Fact]
    public void Volume_cannot_exceed_the_outer_dimensions_and_trailer_data_must_match_the_trailer_flag()
    {
        Assert.False(VehicleSpecification.TryCreate(null, null, null, null, 10_000m, 5_000m, 2m, 2m, 2m, 9m, false, null, null, null, null, 2026, out _, out var volume));
        Assert.Equal("Vehicle.VolumeInvalid", volume.Code);

        Assert.False(VehicleSpecification.TryCreate(null, null, null, null, 10_000m, 5_000m, 9m, 2.5m, 3m, null, true, null, null, null, null, 2026, out _, out var missing));
        Assert.Equal("Vehicle.TrailerInvalid", missing.Code);

        Assert.False(VehicleSpecification.TryCreate(null, null, null, null, 10_000m, 5_000m, 9m, 2.5m, 3m, null, false, TrailerType.SemiTrailer, null, null, null, 2026, out _, out var unexpected));
        Assert.Equal("Vehicle.TrailerInvalid", unexpected.Code);

        Assert.False(VehicleSpecification.TryCreate(null, null, 2028, null, 10_000m, 5_000m, 9m, 2.5m, 3m, null, false, null, null, null, null, 2026, out _, out var year));
        Assert.Equal("Vehicle.ManufactureYearInvalid", year.Code);
    }

    [Fact]
    public void Body_types_must_be_compatible_with_the_vehicle_type()
    {
        Assert.False(VehicleClassification.TryCreate(Tractor, Box, false, null, out _, out var tractorBody));
        Assert.Equal("Vehicle.BodyTypeNotAllowed", tractorBody.Code);

        Assert.False(VehicleClassification.TryCreate(Truck, null, false, null, out _, out var required));
        Assert.Equal("Vehicle.BodyTypeRequired", required.Code);

        Assert.False(VehicleClassification.TryCreate(Van, Flatbed, false, null, out _, out var incompatible));
        Assert.Equal("Vehicle.BodyTypeIncompatible", incompatible.Code);

        Assert.False(VehicleClassification.TryCreate(Van, Box, hasTrailer: true, null, out _, out var trailer));
        Assert.Equal("Vehicle.TrailerNotSupported", trailer.Code);

        Assert.True(VehicleClassification.TryCreate(Tractor, null, hasTrailer: true, null, out _, out _));
    }

    [Fact]
    public void An_inactive_body_type_cannot_be_chosen_but_can_be_kept()
    {
        Assert.False(VehicleClassification.TryCreate(Truck, RetiredBody, false, null, out _, out var failure));
        Assert.Equal("Vehicle.BodyTypeInactive", failure.Code);

        Assert.True(VehicleClassification.TryCreate(Truck, RetiredBody, false, (Truck.Id, RetiredBody.Id), out _, out _));
    }

    [Fact]
    public void Registering_a_vehicle_creates_a_pending_ownership_claim_and_no_owner()
    {
        var vehicle = Registered();

        Assert.Equal("51C12345", vehicle.LicensePlate);
        Assert.StartsWith(Vehicle.CodePrefix, vehicle.VehicleCode, StringComparison.Ordinal);
        Assert.Equal(VehicleStatus.Active, vehicle.Status);
        var claim = Assert.Single(vehicle.Ownerships);
        Assert.Equal(OwnershipStatus.PendingVerification, claim.Status);
        Assert.Equal(OwnershipClaimType.Registration, claim.ClaimType);
        Assert.Null(vehicle.VerifiedOwnership);
        Assert.Equal(PartyReference.User(OwnerUser), vehicle.ManagingParty);
    }

    [Fact]
    public void Status_transitions_follow_the_lifecycle()
    {
        var vehicle = Registered();
        vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, Now);
        Fails(() => vehicle.ChangeStatus(VehicleStatus.Inactive, OwnerUser, Now), "Vehicle.StatusUnchanged");
        vehicle.ChangeStatus(VehicleStatus.Active, OwnerUser, Now);
        vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);

        Fails(() => vehicle.ChangeStatus(VehicleStatus.Active, OwnerUser, Now), "Vehicle.Decommissioned");
        Fails(() => vehicle.UpdateSpecification(Classify(Truck, Box), Spec(), Now), "Vehicle.Decommissioned");
        Fails(() => vehicle.RecordInspection(Inspection(), null, OwnerUser, Now), "Vehicle.Decommissioned");
    }

    [Fact]
    public void Decommissioning_cancels_pending_claims_and_terminates_agreements_but_keeps_history()
    {
        var vehicle = Eligible();
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);

        vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);

        Assert.Equal(OwnershipStatus.Cancelled, transfer.Status);
        Assert.NotNull(vehicle.VerifiedOwnership);
        Assert.All(vehicle.OperatingAgreements, a => Assert.Equal(AgreementStatus.Terminated, a.Status));
        Assert.Single(vehicle.Inspections);
    }
}
