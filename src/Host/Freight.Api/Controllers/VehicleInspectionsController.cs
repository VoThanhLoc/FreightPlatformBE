using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Common;
using Vehicles.Application.Inspections;

namespace Freight.Api.Controllers;

/// <summary>Inspection history. Records are never overwritten; only platform-approved, unexpired passes count as valid.</summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/inspections")]
public sealed class VehicleInspectionsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<InspectionDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Record(Guid vehicleId, RecordInspectionRequest request, [FromServices] InspectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RecordAsync(
            new RecordInspectionCommand(vehicleId, request.InspectionNumber, request.InspectionCenter, request.InspectedAt!.Value, request.Status, request.ValidFrom, request.ExpiresAt, request.DocumentId),
            cancellationToken);
        return result.ToActionResult(this, inspection => CreatedAtAction(nameof(List), new { vehicleId }, inspection));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<InspectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid vehicleId, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] InspectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListAsync(vehicleId, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("current")]
    [ProducesResponseType<CurrentInspectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrent(Guid vehicleId, [FromServices] InspectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetCurrentAsync(vehicleId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpPost("{inspectionId:guid}/submit")]
    [ProducesResponseType<InspectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(Guid vehicleId, Guid inspectionId, [FromServices] InspectionHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.SubmitAsync(vehicleId, inspectionId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
