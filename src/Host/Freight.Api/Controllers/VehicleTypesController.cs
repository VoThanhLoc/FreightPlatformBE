using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Vehicles;

namespace Freight.Api.Controllers;

/// <summary>Vehicle and body type master data (seeded; managed by platform operators later).</summary>
[ApiController]
[Route("api/vehicle-types")]
public sealed class VehicleTypesController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<VehicleMasterDataDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromServices] VehicleQueriesHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.GetMasterDataAsync(cancellationToken));
}
