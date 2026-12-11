using Drivers.Application.Affiliations;
using Drivers.Application.Common;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// An organization's driver affiliations (employment or contracting history). Created, suspended, reactivated and
/// terminated by OWNER/ADMIN (DRIVERS.AFFILIATION.MANAGE), only for members who joined with the DRIVER role and have a
/// driver profile. Another organization's affiliations are reported as not found.
/// </summary>
[ApiController]
[Route("api/organizations/{organizationId:guid}/driver-affiliations")]
public sealed class DriverAffiliationsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid organizationId, CreateAffiliationRequest request, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(new CreateAffiliationCommand(organizationId, request.DriverUserId!.Value, request.AffiliationType, request.StartDate), cancellationToken);
        return result.ToActionResult(this, affiliation => CreatedAtAction(nameof(Get), new { organizationId, affiliationId = affiliation.Id }, affiliation));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<AffiliationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid organizationId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListForOrganizationAsync(organizationId, status, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("{affiliationId:guid}")]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid organizationId, Guid affiliationId, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetForOrganizationAsync(organizationId, affiliationId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("{affiliationId:guid}/suspend")]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suspend(Guid organizationId, Guid affiliationId, DriverReasonRequest request, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.SuspendAsync(organizationId, affiliationId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("{affiliationId:guid}/reactivate")]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivate(Guid organizationId, Guid affiliationId, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ReactivateAsync(organizationId, affiliationId, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>Ends the affiliation (kept as history) and the organization's assignments of the driver.</summary>
    [HttpPost("{affiliationId:guid}/terminate")]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Terminate(Guid organizationId, Guid affiliationId, DriverReasonRequest request, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.TerminateAsync(organizationId, affiliationId, request.Reason, cancellationToken)).ToActionResult(this, Ok);
}
