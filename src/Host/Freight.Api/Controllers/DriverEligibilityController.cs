using Drivers.Application.Eligibility;
using Drivers.Contracts;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>Checks a driver, optionally for an organization and a vehicle: ELIGIBLE, INELIGIBLE or NEEDS_REVIEW with reason codes. Read-only.</summary>
[ApiController]
[Route("api/drivers/{driverId:guid}/eligibility-checks")]
public sealed class DriverEligibilityController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<DriverEligibilityResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Check(Guid driverId, DriverEligibilityCheckRequest request, [FromServices] CheckDriverEligibilityHandler handler, CancellationToken cancellationToken) =>
        (await handler.CheckAsync(driverId, request.OrganizationId, request.VehicleId, cancellationToken)).ToActionResult(this, Ok);
}
