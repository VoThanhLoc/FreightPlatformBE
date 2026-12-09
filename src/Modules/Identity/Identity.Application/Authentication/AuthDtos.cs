using Identity.Application.Users;

namespace Identity.Application.Authentication;

/// <summary>Request metadata captured by the API (never supplied as trusted identity by the client).</summary>
public sealed record ClientContext(string? IpAddress, string? UserAgent);

public sealed record RegisterCommand(string? Email, string? PhoneNumber, string Password, string ConfirmPassword, string FullName);

public sealed record LoginCommand(string Identifier, string Password, string? DeviceName, string? DeviceId, ClientContext Client);

public sealed record RefreshTokenCommand(string RefreshToken, ClientContext Client);

public sealed record ChangePasswordCommand(Guid UserId, string CurrentPassword, string NewPassword, string ConfirmNewPassword, ClientContext Client);

/// <summary>Tokens issued at sign-in or refresh. The refresh token is returned once and never stored in plain text.</summary>
public sealed record AuthTokensDto(
    string TokenType,
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    Guid SessionId,
    UserDto User);
