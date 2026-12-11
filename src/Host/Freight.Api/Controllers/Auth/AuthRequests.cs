using System.ComponentModel.DataAnnotations;

namespace Freight.Api.Controllers.Auth;

// Transport-level validation (presence and size caps). Business validation (formats, password policy, duplicates)
// is done by the Identity use cases, which return 400/409 ProblemDetails with an errorCode.

public sealed record RegisterRequest(
    [StringLength(254)] string? Email,
    [StringLength(32)] string? PhoneNumber,
    [Required, StringLength(128)] string? Password,
    [Required, StringLength(128)] string? ConfirmPassword,
    [Required, StringLength(200)] string? FullName);

public sealed record LoginRequest(
    [Required, StringLength(254)] string? Identifier,
    [Required, StringLength(128)] string? Password,
    [StringLength(100)] string? DeviceName,
    [StringLength(100)] string? DeviceId);

/// <summary>Native mode: the refresh token (required). Browser mode: must be omitted; the cookie carries it.</summary>
public sealed record RefreshTokenRequest([RequiredUnlessBrowserClient, StringLength(100)] string? RefreshToken);

public sealed record ChangePasswordRequest(
    [Required, StringLength(128)] string? CurrentPassword,
    [Required, StringLength(128)] string? NewPassword,
    [Required, StringLength(128)] string? ConfirmNewPassword);
