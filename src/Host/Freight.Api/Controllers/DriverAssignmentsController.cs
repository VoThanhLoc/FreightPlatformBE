using Drivers.Application.Assignments;
using Drivers.Application.Common;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// Driver-to-vehicle assignments, made by the vehicle's verified owner or an operator under an agreement in effect. A
/// driver drives one vehicle at a time; a vehicle has one PRIMARY driver at a time plus any number of CO_DRIVERs.
/// Visible to the driver, the assigning user, and members of the assigning organization with DRIVERS.ASSIGNMENT.READ.
/// </summary>
[ApiController]
[Route("api/driver-assignments")]
public sealed class DriverAssignmentsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<AssignmentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateAssignmentRequest request, [FromServices] AssignmentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(
            new CreateAssignmentCommand(request.DriverId!.Value, request.VehicleId!.Value, request.AssignAs, request.OrganizationId, request.AssignmentType, request.StartDate, request.EndDate),
            cancellationToken);
        return result.ToActionResult(this, assignment => CreatedAtAction(nameof(Get), new { assignmentId = assignment.Id }, assignment));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<AssignmentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] Guid? driverId,
        [FromQuery] Guid? vehicleId,
        [FromQuery] Guid? organizationId,
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] AssignmentHandler handler,
        CancellationToken cancellationToken) =>
        (await handler.ListAsync(driverId, vehicleId, organizationId, status, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("{assignmentId:guid}")]
    [ProducesResponseType<AssignmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid assignmentId, [FromServices] AssignmentHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAsync(assignmentId, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>Ends the assignment (or cancels it if it has not started); by the assigning party or the driver.</summary>
    [HttpPost("{assignmentId:guid}/end")]
    [ProducesResponseType<AssignmentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> End(Guid assignmentId, DriverReasonRequest request, [FromServices] AssignmentHandler handler, CancellationToken cancellationToken) =>
        (await handler.EndAsync(assignmentId, request.Reason, cancellationToken)).ToActionResult(this, Ok);
}
