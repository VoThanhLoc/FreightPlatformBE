using BuildingBlocks.Application.Abstractions;
using Freight.Api.Controllers.Auth;
using Freight.Api.Extensions;
using Identity.Application.Authentication;
using Identity.Application.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freight.Api.Controllers;

/// <summary>Account authentication. The user id always comes from the validated access token, never from the request body.</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(ICurrentUser currentUser) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("register")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterRequest request, [FromServices] RegisterHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new RegisterCommand(request.Email, request.PhoneNumber, request.Password!, request.ConfirmPassword!, request.FullName!),
            cancellationToken);
        return result.ToActionResult(this, user => StatusCode(StatusCodes.Status201Created, user));
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("login")]
    [ProducesResponseType<AuthTokensDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request, [FromServices] LoginHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new LoginCommand(request.Identifier!, request.Password!, request.DeviceName, request.DeviceId, ClientContext()),
            cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("refresh-token")]
    [ProducesResponseType<AuthTokensDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshToken(RefreshTokenRequest request, [FromServices] RefreshTokenHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RefreshTokenCommand(request.RefreshToken!, ClientContext()), cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Signs out the session of the given refresh token. Idempotent: always 204.</summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(RefreshTokenRequest request, [FromServices] LogoutHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RefreshTokenCommand(request.RefreshToken!, ClientContext()), cancellationToken);
        return result.ToActionResult(this, NoContent);
    }

    [Authorize]
    [HttpPost("logout-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAll([FromServices] LogoutAllHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(CurrentUserId(), ClientContext(), cancellationToken);
        return result.ToActionResult(this, NoContent);
    }

    /// <summary>Changes the password and revokes every session: all devices must sign in again.</summary>
    [Authorize]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("change-password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, [FromServices] ChangePasswordHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new ChangePasswordCommand(CurrentUserId(), request.CurrentPassword!, request.NewPassword!, request.ConfirmNewPassword!, ClientContext()),
            cancellationToken);
        return result.ToActionResult(this, NoContent);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me([FromServices] GetUserHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(CurrentUserId(), cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    private Guid CurrentUserId() =>
        currentUser.UserId ?? throw new InvalidOperationException("An authenticated request has no user id.");

    private ClientContext ClientContext() =>
        new(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
}
