using System.Security.Claims;
using Identity.Application.Abstractions;

namespace Freight.Api.Authentication;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The authenticated user's id from the <c>sub</c> claim of the validated access token.</summary>
    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(AccessTokenClaims.Subject), out var userId) ? userId : null;

    public static Guid? GetSessionId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(AccessTokenClaims.SessionId), out var sessionId) ? sessionId : null;
}
