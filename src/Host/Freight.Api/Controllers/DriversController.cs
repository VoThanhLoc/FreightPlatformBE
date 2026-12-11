using Drivers.Application.Affiliations;
using Drivers.Application.Common;
using Drivers.Application.Profiles;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// Driver profiles. <c>me</c> is the caller's own profile (one per account, created by the account holder). Other drivers
/// are visible only while they have an open affiliation with one of the caller's organizations; any other driver is
/// reported as not found.
/// </summary>
[ApiController]
[Route("api/drivers")]
public sealed class DriversController : ControllerBase
{
    /// <summary>Creates the caller's driver profile.</summary>
    [HttpPost("me")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> RegisterMe(DriverProfileRequest request, [FromServices] DriverProfileHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RegisterMeAsync(new DriverProfileCommand(request.ProfessionalSinceYear, request.HomeBase), cancellationToken);
        return result.ToActionResult(this, driver => CreatedAtAction(nameof(Get), new { driverId = driver.Id }, driver));
    }

    [HttpGet("me")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMe([FromServices] DriverProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetMeAsync(cancellationToken)).ToActionResult(this, Ok);

    [HttpPut("me")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateMe(DriverProfileRequest request, [FromServices] DriverProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.UpdateMeAsync(new DriverProfileCommand(request.ProfessionalSinceYear, request.HomeBase), cancellationToken)).ToActionResult(this, Ok);

    /// <summary>The caller stops driving: their active and future assignments end.</summary>
    [HttpPost("me/deactivate")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeactivateMe([FromServices] DriverProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.DeactivateMeAsync(cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("me/reactivate")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReactivateMe([FromServices] DriverProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.ReactivateMeAsync(cancellationToken)).ToActionResult(this, Ok);

    /// <summary>The caller's affiliations with organizations (all statuses).</summary>
    [HttpGet("me/affiliations")]
    [ProducesResponseType<IReadOnlyList<AffiliationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MyAffiliations([FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListMineAsync(cancellationToken)).ToActionResult(this, Ok);

    /// <summary>The caller leaves an organization; that organization's assignments of the caller end.</summary>
    [HttpPost("me/affiliations/{affiliationId:guid}/resign")]
    [ProducesResponseType<AffiliationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Resign(Guid affiliationId, DriverReasonRequest request, [FromServices] AffiliationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ResignAsync(affiliationId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>The caller's own profile and drivers affiliated with organizations where the caller may read drivers.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<DriverDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? organizationId,
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] DriverProfileHandler handler,
        CancellationToken cancellationToken) =>
        (await handler.ListAsync(organizationId, status, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("{driverId:guid}")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid driverId, [FromServices] DriverProfileHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAsync(driverId, cancellationToken)).ToActionResult(this, Ok);
}
