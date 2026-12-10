using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Common;
using Vehicles.Application.Vehicles;

namespace Freight.Api.Controllers;

/// <summary>
/// Vehicles the caller manages (verified owner, or registering party until ownership is verified) or operates under an
/// operating agreement in effect. Any other vehicle is reported as not found.
/// </summary>
[ApiController]
[Route("api/vehicles")]
public sealed class VehiclesController : ControllerBase
{
    /// <summary>Registers a vehicle with a pending ownership claim for the caller or one of their organizations.</summary>
    [HttpPost]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterVehicleRequest request, [FromServices] RegisterVehicleHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new RegisterVehicleCommand(request.LicensePlate, request.Specification!.ToInput(), request.OwnerType, request.OwnerOrganizationId, request.OwnershipStartDate!.Value),
            cancellationToken);
        return result.ToActionResult(this, vehicle => CreatedAtAction(nameof(Get), new { vehicleId = vehicle.Id }, vehicle));
    }

    /// <summary>Vehicles accessible to the caller, filtered by status, plate prefix, vehicle type or body type.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<VehicleSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? licensePlate,
        [FromQuery] string? vehicleType,
        [FromQuery] string? bodyType,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] VehicleQueriesHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.ListAsync(status, licensePlate, vehicleType, bodyType, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{vehicleId:guid}")]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid vehicleId, [FromServices] VehicleQueriesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetAsync(vehicleId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Updates the specification (the licence plate is fixed at registration).</summary>
    [HttpPut("{vehicleId:guid}")]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid vehicleId, UpdateVehicleRequest request, [FromServices] VehicleCommandsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.UpdateAsync(new UpdateVehicleCommand(vehicleId, request.Specification!.ToInput()), cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Sets ACTIVE, INACTIVE or DECOMMISSIONED (final; ends open agreements and claims).</summary>
    [HttpPost("{vehicleId:guid}/status")]
    [ProducesResponseType<VehicleDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ChangeStatus(Guid vehicleId, ChangeVehicleStatusRequest request, [FromServices] VehicleCommandsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ChangeStatusAsync(vehicleId, request.Status, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
