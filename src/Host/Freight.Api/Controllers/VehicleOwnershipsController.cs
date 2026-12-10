using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Common;
using Vehicles.Application.Ownerships;

namespace Freight.Api.Controllers;

/// <summary>
/// Ownership history and claims. Claims and transfers stay <c>PENDING_VERIFICATION</c> until a platform operator verifies
/// them; a transferee gains no access before that.
/// </summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/ownerships")]
public sealed class VehicleOwnershipsController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<OwnershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListHistory(Guid vehicleId, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] OwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListHistoryAsync(vehicleId, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("current")]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCurrent(Guid vehicleId, [FromServices] OwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetCurrentAsync(vehicleId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Re-files the registering party's ownership claim (after a rejection or withdrawal).</summary>
    [HttpPost]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Claim(Guid vehicleId, ClaimOwnershipRequest request, [FromServices] OwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ClaimAsync(new ClaimOwnershipCommand(vehicleId, request.OwnershipStartDate!.Value, request.SupportingDocumentId), cancellationToken);
        return result.ToActionResult(this, ownership => CreatedAtAction(nameof(ListHistory), new { vehicleId }, ownership));
    }

    /// <summary>Requests a transfer from the verified owner to another user or organization.</summary>
    [HttpPost("transfers")]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Transfer(Guid vehicleId, TransferOwnershipRequest request, [FromServices] OwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.TransferAsync(
            new TransferOwnershipCommand(vehicleId, request.NewOwnerType, request.NewOwnerUserId, request.NewOwnerOrganizationId, request.TransferDate!.Value, request.SupportingDocumentId),
            cancellationToken);
        return result.ToActionResult(this, ownership => CreatedAtAction(nameof(ListHistory), new { vehicleId }, ownership));
    }

    [HttpPost("{ownershipId:guid}/withdraw")]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Withdraw(Guid vehicleId, Guid ownershipId, [FromServices] OwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.WithdrawAsync(vehicleId, ownershipId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
