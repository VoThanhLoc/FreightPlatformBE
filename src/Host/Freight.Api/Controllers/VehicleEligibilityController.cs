using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Eligibility;
using Vehicles.Contracts;

namespace Freight.Api.Controllers;

/// <summary>Checks a vehicle against requirements: ELIGIBLE, INELIGIBLE or NEEDS_REVIEW with reason codes. Read-only.</summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/eligibility-checks")]
public sealed class VehicleEligibilityController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<VehicleEligibilityResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Check(Guid vehicleId, EligibilityCheckRequest request, [FromServices] CheckEligibilityHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(vehicleId, request.ToRequirements(), cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
