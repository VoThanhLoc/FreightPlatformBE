using Freight.Api.Authorization;
using Freight.Api.Controllers.Lookups;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Organizations.Application.Common;
using Organizations.Application.Organizations;

namespace Freight.Api.Controllers;

/// <summary>
/// Search of active organizations by code prefix or name, to choose one as an operating agreement operator. Scoped to a
/// vehicle whose agreements the caller manages (<see cref="LookupContextAuthorizer"/>), rate limited per user. Returns only
/// id, code, name and type.
/// </summary>
[ApiController]
[Route("api/organization-directory")]
public sealed class OrganizationDirectoryController : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting(RateLimitingExtensions.LookupPolicy)]
    [ProducesResponseType<PagedResult<OrganizationLookupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Search([FromQuery] OrganizationDirectoryRequest request, [FromServices] LookupContextAuthorizer authorizer, [FromServices] SearchOrganizationDirectoryHandler handler, CancellationToken cancellationToken)
    {
        // [Required] has been enforced by [ApiController] model validation (400) before this action runs.
        if (request.VehicleId is not { } vehicleId)
        {
            return this.Problem(LookupContextAuthorizer.ContextInvalid);
        }

        var authorized = await authorizer.AuthorizeVehicleAgreementsAsync(vehicleId, cancellationToken);
        if (authorized.IsFailure)
        {
            return this.Problem(authorized.Error);
        }

        var result = await handler.HandleAsync(request.Search, request.Type, request.Page, request.PageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
