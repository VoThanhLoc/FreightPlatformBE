namespace Vehicles.Domain.Agreements;

/// <summary>Compatibility of operating rights. Two agreements in effect on the same day conflict unless both are non-exclusive.</summary>
public static class AgreementRights
{
    public static bool IsExclusive(AgreementType type) => type != AgreementType.ServiceContract;

    public static bool AreCompatible(AgreementType first, AgreementType second) => !IsExclusive(first) && !IsExclusive(second);
}
