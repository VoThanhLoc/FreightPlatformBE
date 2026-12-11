using Drivers.Application.Licenses;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>Driving licence classes and what they allow (seeded master data of the Drivers module).</summary>
[ApiController]
[Route("api/license-classes")]
public sealed class LicenseClassesController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LicenseClassDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromServices] LicenseHandler handler, CancellationToken cancellationToken) =>
        Ok(await handler.ListClassesAsync(cancellationToken));
}
