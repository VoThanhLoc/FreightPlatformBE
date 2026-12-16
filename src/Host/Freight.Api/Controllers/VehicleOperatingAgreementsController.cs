using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;

namespace Freight.Api.Controllers;

/// <summary>
/// Operating agreements: who may operate a vehicle, granted by its verified owner. Only a platform operator activates one.
/// Operating a vehicle grants neither ownership nor carrier contracting responsibility.
/// </summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/operating-agreements")]
public sealed class VehicleOperatingAgreementsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid vehicleId, CreateOperatingAgreementRequest request, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.CreateAsync(
            new CreateAgreementCommand(vehicleId, request.AgreementType, request.OperatorType, request.OperatorUserId, request.OperatorOrganizationId, request.StartDate!.Value, request.EndDate, request.AgreementDocumentId),
            cancellationToken);
        return result.ToActionResult(this, agreement => CreatedAtAction(nameof(Get), new { vehicleId, agreementId = agreement.Id }, agreement));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<AgreementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid vehicleId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListForVehicleAsync(vehicleId, status, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{agreementId:guid}")]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid vehicleId, Guid agreementId, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetAsync(vehicleId, agreementId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>The recorded history of one agreement, oldest first, for the callers who may read the agreement.</summary>
    [HttpGet("{agreementId:guid}/history")]
    [ProducesResponseType<PagedResult<AgreementHistoryEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> History(Guid vehicleId, Guid agreementId, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetHistoryAsync(vehicleId, agreementId, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Submits a draft for platform verification.</summary>
    [HttpPost("{agreementId:guid}/submit")]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(Guid vehicleId, Guid agreementId, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.SubmitAsync(vehicleId, agreementId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Ends the agreement (either party); its record is kept.</summary>
    [HttpPost("{agreementId:guid}/terminate")]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Terminate(Guid vehicleId, Guid agreementId, ReasonRequest request, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.TerminateAsync(vehicleId, agreementId, request.Reason, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Agreements across vehicles that the caller (or an organization of theirs) granted or holds.</summary>
    /// <param name="role"><c>OWNER</c> or <c>OPERATOR</c>; both when omitted.</param>
    [HttpGet("/api/vehicle-operating-agreements")]
    [ProducesResponseType<PagedResult<AgreementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMine([FromQuery] string? role, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] AgreementHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListMineAsync(role, status, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
