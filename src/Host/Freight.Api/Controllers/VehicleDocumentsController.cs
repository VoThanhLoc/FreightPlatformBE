using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Common;
using Vehicles.Application.Documents;

namespace Freight.Api.Controllers;

/// <summary>
/// Vehicle document metadata. No file storage is integrated: there is no upload endpoint and registered documents stay
/// <c>PENDING_UPLOAD</c>. Operators see only road documents; anyone unrelated to the vehicle gets 404.
/// </summary>
[ApiController]
[Route("api/vehicles/{vehicleId:guid}/documents")]
public sealed class VehicleDocumentsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<VehicleDocumentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(Guid vehicleId, RegisterVehicleDocumentRequest request, [FromServices] VehicleDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RegisterAsync(
            new RegisterVehicleDocumentCommand(vehicleId, request.DocumentType, request.OriginalFileName, request.ContentType, request.FileSize!.Value, request.IssuedAt, request.ExpiresAt),
            cancellationToken);
        return result.ToActionResult(this, document => CreatedAtAction(nameof(Get), new { vehicleId, documentId = document.Id }, document));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<VehicleDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid vehicleId, [FromQuery] string? type, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] VehicleDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListAsync(vehicleId, type, status, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{documentId:guid}")]
    [ProducesResponseType<VehicleDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid vehicleId, Guid documentId, [FromServices] VehicleDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetAsync(vehicleId, documentId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
