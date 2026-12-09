namespace Identity.Domain.Sessions;

/// <summary>
/// Optional, user-visible session metadata (so a user can recognise their sessions). No device fingerprinting:
/// only what the client chooses to send plus the request's IP address and user agent.
/// </summary>
public sealed record DeviceInfo(string? DeviceName, string? DeviceId, string? IpAddress, string? UserAgent)
{
    public const int DeviceNameMaxLength = 100;
    public const int DeviceIdMaxLength = 100;
    public const int UserAgentMaxLength = 512;

    public static DeviceInfo Create(string? deviceName, string? deviceId, string? ipAddress, string? userAgent) =>
        new(
            Truncate(deviceName, DeviceNameMaxLength),
            Truncate(deviceId, DeviceIdMaxLength),
            Truncate(ipAddress, RefreshToken.IpAddressMaxLength),
            Truncate(userAgent, UserAgentMaxLength));

    private static string? Truncate(string? value, int maxLength)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
