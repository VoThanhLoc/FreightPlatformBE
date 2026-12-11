namespace Drivers.Domain.LicenseClasses;

/// <summary><c>CURRENT</c>: classes issued since 1 January 2025; <c>LEGACY</c>: older classes, valid until their expiry.</summary>
public enum LicenseRegime
{
    Current = 1,
    Legacy = 2,
}
