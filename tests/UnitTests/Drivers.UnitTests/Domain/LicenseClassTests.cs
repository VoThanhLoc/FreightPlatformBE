using Drivers.Domain.LicenseClasses;
using static Drivers.UnitTests.Support.DriverBuilder;

namespace Drivers.UnitTests.Domain;

public sealed class LicenseClassTests
{
    [Theory]
    [InlineData("B", 3_500, LicenseCoverage.Covered)]
    [InlineData("B", 3_501, LicenseCoverage.WeightNotCovered)]
    [InlineData("C1", 7_500, LicenseCoverage.Covered)]
    [InlineData("C1", 7_501, LicenseCoverage.WeightNotCovered)]
    [InlineData("C", 40_000, LicenseCoverage.Covered)]
    [InlineData("LEGACY_B2", 3_501, LicenseCoverage.WeightNotCovered)]
    [InlineData("LEGACY_C", 24_000, LicenseCoverage.Covered)]
    [InlineData("D", 24_000, LicenseCoverage.Covered)]
    public void Gross_weight_limits(string code, int grossWeight, LicenseCoverage expected)
    {
        Assert.Equal(expected, Class(code).Covers(Truck(grossWeight)));
    }

    [Theory]
    [InlineData("C", 750, LicenseCoverage.Covered)]
    [InlineData("C", 751, LicenseCoverage.TrailerNotCovered)]
    [InlineData("CE", 20_000, LicenseCoverage.Covered)]
    [InlineData("LEGACY_FC", 20_000, LicenseCoverage.Covered)]
    [InlineData("BE", 5_000, LicenseCoverage.WeightNotCovered)]
    public void Full_trailers_need_a_trailer_class_above_750_kg(string code, int trailerWeight, LicenseCoverage expected)
    {
        Assert.Equal(expected, Class(code).Covers(WithTrailer(code == "BE" ? 10_000m : 12_000m, trailerWeight)));
    }

    [Fact]
    public void A_light_class_with_a_small_trailer_of_unknown_weight_cannot_be_decided()
    {
        Assert.Equal(LicenseCoverage.TrailerWeightUnknown, Class("C").Covers(WithTrailer(12_000m, null)));
        Assert.Equal(LicenseCoverage.Covered, Class("CE").Covers(WithTrailer(12_000m, null)));
    }

    [Theory]
    [InlineData("CE", LicenseCoverage.Covered)]
    [InlineData("DE", LicenseCoverage.Covered)]
    [InlineData("LEGACY_FC", LicenseCoverage.Covered)]
    [InlineData("C", LicenseCoverage.TrailerNotCovered)]
    [InlineData("C1E", LicenseCoverage.WeightNotCovered)]
    [InlineData("LEGACY_FD", LicenseCoverage.TrailerNotCovered)]
    public void Tractor_units_need_a_semi_trailer_class(string code, LicenseCoverage expected)
    {
        Assert.Equal(expected, Class(code).Covers(Tractor()));
    }

    [Fact]
    public void A_truck_towing_a_semi_trailer_is_treated_like_a_tractor_combination()
    {
        Assert.Equal(LicenseCoverage.TrailerNotCovered, Class("C").Covers(WithTrailer(10_000m, 20_000m, "SEMI_TRAILER")));
        Assert.Equal(LicenseCoverage.Covered, Class("CE").Covers(WithTrailer(10_000m, 20_000m, "SEMI_TRAILER")));
    }

    [Fact]
    public void The_seeded_catalog_has_unique_codes_and_ids_and_no_legacy_B1()
    {
        var all = LicenseClassCatalog.All;
        Assert.Equal(20, all.Count);
        Assert.Equal(all.Count, all.Select(c => c.Code).Distinct().Count());
        Assert.Equal(all.Count, all.Select(c => c.Id).Distinct().Count());
        Assert.DoesNotContain(all, c => c.Code == "LEGACY_B1");
        Assert.All(all, c => Assert.True(c.HasExpiry && c.IsActive));
        Assert.All(all.Where(c => c.Regime == LicenseRegime.Legacy), c => Assert.StartsWith("LEGACY_", c.Code, StringComparison.Ordinal));
    }
}
