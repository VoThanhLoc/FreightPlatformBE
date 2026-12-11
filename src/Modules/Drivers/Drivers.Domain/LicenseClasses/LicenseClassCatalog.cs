namespace Drivers.Domain.LicenseClasses;

/// <summary>
/// The licence classes seeded by the initial migration (fixed ids), for goods vehicles in Viet Nam:
/// <list type="bullet">
/// <item><b>Current</b> classes of the 2024 Road Traffic Order and Safety Law (in force since 1 January 2025): B, C1, C,
/// D1, D2, D and the trailer classes BE, C1E, CE, D1E, D2E, DE. Passenger classes D1/D2/D are seeded as also covering the
/// goods vehicles of classes B, C1 and C.</item>
/// <item><b>Legacy</b> classes issued before 2025 (still valid until their expiry), prefixed <c>LEGACY_</c> because the new
/// law reuses their letters: B2, C, D, E, FB2, FC, FD, FE. The old non-professional B1 class is not seeded: it never
/// allowed driving for hire.</item>
/// </list>
/// Motorcycle classes are not seeded (the Vehicles module has no motorcycle types). The limits are the platform's reading
/// of the law and <b>must be confirmed by the business</b>; they are data and can be corrected without a code change.
/// </summary>
public static class LicenseClassCatalog
{
    private const decimal LightTrailer = 750m;

    public static IReadOnlyList<LicenseClass> All { get; } =
    [
        Current(1, "B", "B: cars up to 8 seats and trucks up to 3,500 kg; trailer up to 750 kg", 3_500m, LightTrailer, false, 10),
        Current(2, "C1", "C1: trucks over 3,500 kg up to 7,500 kg (and class B); trailer up to 750 kg", 7_500m, LightTrailer, false, 20),
        Current(3, "C", "C: trucks over 7,500 kg (and classes B, C1); trailer up to 750 kg", null, LightTrailer, false, 30),
        Current(4, "D1", "D1: buses 9 to 16 seats (and classes B, C1, C); trailer up to 750 kg", null, LightTrailer, false, 40),
        Current(5, "D2", "D2: buses 17 to 29 seats (and classes B, C1, C, D1); trailer up to 750 kg", null, LightTrailer, false, 50),
        Current(6, "D", "D: buses over 29 seats (and classes B, C1, C, D1, D2); trailer up to 750 kg", null, LightTrailer, false, 60),
        Current(7, "BE", "BE: class B vehicles with a trailer over 750 kg", 3_500m, null, false, 70),
        Current(8, "C1E", "C1E: class C1 vehicles with a trailer over 750 kg", 7_500m, null, false, 80),
        Current(9, "CE", "CE: class C vehicles with a trailer over 750 kg; tractor units with a semi-trailer", null, null, true, 90),
        Current(10, "D1E", "D1E: class D1 vehicles with a trailer over 750 kg", null, null, false, 100),
        Current(11, "D2E", "D2E: class D2 vehicles with a trailer over 750 kg", null, null, false, 110),
        Current(12, "DE", "DE: class D vehicles with a trailer over 750 kg; tractor units with a semi-trailer", null, null, true, 120),
        Legacy(21, "LEGACY_B2", "B2 (before 2025): cars and trucks under 3,500 kg, professional", 3_500m, LightTrailer, false, 210),
        Legacy(22, "LEGACY_C", "C (before 2025): trucks of 3,500 kg and over (and B2)", null, LightTrailer, false, 220),
        Legacy(23, "LEGACY_D", "D (before 2025): buses 10 to 30 seats (and B2, C)", null, LightTrailer, false, 230),
        Legacy(24, "LEGACY_E", "E (before 2025): buses over 30 seats (and B2, C, D)", null, LightTrailer, false, 240),
        Legacy(25, "LEGACY_FB2", "FB2 (before 2025): B2 vehicles with a trailer", 3_500m, null, false, 250),
        Legacy(26, "LEGACY_FC", "FC (before 2025): C vehicles with a trailer; tractor units with a semi-trailer", null, null, true, 260),
        Legacy(27, "LEGACY_FD", "FD (before 2025): D vehicles with a trailer", null, null, false, 270),
        Legacy(28, "LEGACY_FE", "FE (before 2025): E vehicles with a trailer", null, null, false, 280),
    ];

    public static LicenseClass ByCode(string code) => All.Single(c => c.Code == code);

    private static LicenseClass Current(int n, string code, string name, decimal? maxGross, decimal? maxTrailer, bool semiTrailer, int sortOrder) =>
        LicenseClass.Create(IdFor(n), code, name, LicenseRegime.Current, maxGross, maxTrailer, semiTrailer, hasExpiry: true, isActive: true, sortOrder);

    private static LicenseClass Legacy(int n, string code, string name, decimal? maxGross, decimal? maxTrailer, bool semiTrailer, int sortOrder) =>
        LicenseClass.Create(IdFor(n), code, name, LicenseRegime.Legacy, maxGross, maxTrailer, semiTrailer, hasExpiry: true, isActive: true, sortOrder);

    private static Guid IdFor(int n) => Guid.Parse($"01970000-0000-7000-8000-000000000{500 + n:D3}");
}
