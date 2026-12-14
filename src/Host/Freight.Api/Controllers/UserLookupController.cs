using Freight.Api.Authorization;
using Freight.Api.Controllers.Lookups;
using Freight.Api.Extensions;
using Identity.Application.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freight.Api.Controllers;

/// <summary>
/// Exact lookup of one active user, to choose them as a party (operating agreement operator, affiliated driver). Scoped to
/// the resource the caller manages (<see cref="LookupContextAuthorizer"/>), rate limited per user. Returns only id and full
/// name; unknown and suspended accounts are indistinguishable.
/// </summary>
[ApiController]
[Route("api/identity/user-lookup")]
public sealed class UserLookupController : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting(RateLimitingExtensions.LookupPolicy)]
    [ProducesResponseType<UserLookupDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lookup([FromQuery] UserLookupRequest request, [FromServices] LookupContextAuthorizer authorizer, [FromServices] LookupUserHandler handler, CancellationToken cancellationToken)
    {
        var authorized = await authorizer.AuthorizeAsync(request.VehicleId, request.OrganizationId, cancellationToken);
        if (authorized.IsFailure)
        {
            return this.Problem(authorized.Error);
        }

        var result = await handler.HandleAsync(request.Email, request.PhoneNumber, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
