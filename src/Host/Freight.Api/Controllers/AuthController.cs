using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using Freight.Api.Authentication.BrowserSession;
using Freight.Api.Controllers.Auth;
using Freight.Api.Extensions;
using Identity.Application.Authentication;
using Identity.Application.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freight.Api.Controllers;

/// <summary>
/// Account authentication. The user id always comes from the validated access token, never from the request body.
/// Login, refresh-token, logout and logout-all serve two transports over the same use cases (see <see cref="BrowserClient"/>): native
/// mode carries the refresh token in the JSON body (unchanged contract); browser mode (<c>X-FP-Client: browser</c>,
/// guarded by <see cref="BrowserClientGuardAttribute"/>) carries it only in the HttpOnly refresh cookie.
/// </summary>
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

    /// <summary>
    /// Signs in and opens a new session. Browser mode: when the browser already holds a refresh cookie, the session that
    /// cookie belongs to is signed out (the existing logout use case) after the new sign-in succeeded and before the cookie
    /// is replaced, so a re-login never leaves the previous browser session active behind an overwritten cookie. A failed
    /// login leaves the existing session and cookie untouched.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [BrowserClientGuard]
    [HttpPost("login")]
    [ProducesResponseType<AuthTokensDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<BrowserAuthResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] LoginHandler handler,
        [FromServices] LogoutHandler logoutHandler,
        [FromServices] BrowserRefreshCookie cookie,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new LoginCommand(request.Identifier!, request.Password!, request.DeviceName, request.DeviceId, ClientContext()),
            cancellationToken);
        if (!BrowserClient.IsSelected(Request))
        {
            return result.ToActionResult(this, Ok);
        }

        if (result.IsSuccess && cookie.Read(Request) is { Length: > 0 } previousRefreshToken)
        {
            // Idempotent and always successful: unknown, malformed or already revoked tokens are a no-op.
            var signOut = await logoutHandler.HandleAsync(new RefreshTokenCommand(previousRefreshToken, ClientContext()), cancellationToken);
            if (signOut.IsFailure)
            {
                return this.Problem(signOut.Error);
            }
        }

        return BrowserTokens(result, cookie, clearCookieOnUnauthorized: false);
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [BrowserClientGuard]
    [HttpPost("refresh-token")]
    [ProducesResponseType<AuthTokensDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<BrowserAuthResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RefreshToken(
        RefreshTokenRequest request, [FromServices] RefreshTokenHandler handler, [FromServices] BrowserRefreshCookie cookie, CancellationToken cancellationToken)
    {
        if (!BrowserClient.IsSelected(Request))
        {
            var result = await handler.HandleAsync(new RefreshTokenCommand(request.RefreshToken!, ClientContext()), cancellationToken);
            return result.ToActionResult(this, Ok);
        }

        if (request.RefreshToken is not null)
        {
            return this.Problem(BrowserSessionErrors.RefreshTokenInBody);
        }

        // A missing cookie is an invalid token for the use case (401 without touching the database).
        var browserResult = await handler.HandleAsync(new RefreshTokenCommand(cookie.Read(Request) ?? string.Empty, ClientContext()), cancellationToken);
        return BrowserTokens(browserResult, cookie, clearCookieOnUnauthorized: true);
    }

    /// <summary>
    /// Signs out the session of the given refresh token (body in native mode, cookie in browser mode). Idempotent: always
    /// 204. In browser mode the cookie is deleted on every 204, also when it was missing, unknown or already revoked.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [BrowserClientGuard]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(
        RefreshTokenRequest request, [FromServices] LogoutHandler handler, [FromServices] BrowserRefreshCookie cookie, CancellationToken cancellationToken)
    {
        if (!BrowserClient.IsSelected(Request))
        {
            var result = await handler.HandleAsync(new RefreshTokenCommand(request.RefreshToken!, ClientContext()), cancellationToken);
            return result.ToActionResult(this, NoContent);
        }

        if (request.RefreshToken is not null)
        {
            return this.Problem(BrowserSessionErrors.RefreshTokenInBody);
        }

        var browserResult = await handler.HandleAsync(new RefreshTokenCommand(cookie.Read(Request) ?? string.Empty, ClientContext()), cancellationToken);
        return browserResult.ToActionResult(this, () =>
        {
            cookie.Clear(Response);
            return NoContent();
        });
    }

    /// <summary>
    /// Revokes every session of the authenticated user (bearer access token). Browser mode additionally deletes the
    /// caller's refresh cookie, whose session has just been revoked; native mode is unchanged.
    /// </summary>
    [Authorize]
    [BrowserClientGuard]
    [HttpPost("logout-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LogoutAll([FromServices] LogoutAllHandler handler, [FromServices] BrowserRefreshCookie cookie, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(CurrentUserId(), ClientContext(), cancellationToken);
        return result.ToActionResult(this, () =>
        {
            if (BrowserClient.IsSelected(Request))
            {
                cookie.Clear(Response);
            }

            return NoContent();
        });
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

    /// <summary>
    /// Browser-mode result of login or refresh. Success: the new refresh token goes into the cookie only, the body omits it.
    /// Refresh 401 (invalid, expired, revoked or reused token, or no cookie): the cookie is deleted, because it can never work
    /// again. Every other failure (409 already rotated, 400, a failed login, ...) leaves the cookie as it is: a 409 means a
    /// concurrent request already rotated it, and that request's response carries the current cookie; a failed login must
    /// not end an existing session.
    /// </summary>
    private IActionResult BrowserTokens(Result<AuthTokensDto> result, BrowserRefreshCookie cookie, bool clearCookieOnUnauthorized)
    {
        if (result.IsSuccess)
        {
            cookie.Write(Response, result.Value.RefreshToken, result.Value.RefreshTokenExpiresAt);
            return Ok(BrowserAuthResponse.From(result.Value));
        }

        if (clearCookieOnUnauthorized && result.Error.Type == ErrorType.Unauthorized)
        {
            cookie.Clear(Response);
        }

        return this.Problem(result.Error);
    }

    private Guid CurrentUserId() =>
        currentUser.UserId ?? throw new InvalidOperationException("An authenticated request has no user id.");

    private ClientContext ClientContext() =>
        new(HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Headers.UserAgent.ToString());
}
