using Drivers.Application.Common;
using Drivers.Application.Documents;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// Driver document metadata. No file is uploaded: file storage is not integrated yet, so a registered document stays
/// <c>PENDING_UPLOAD</c>. Organizations see only driving licences and health certificates; identity cards stay private.
/// </summary>
[ApiController]
[Route("api/drivers/{driverId:guid}/documents")]
public sealed class DriverDocumentsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<DriverDocumentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(Guid driverId, RegisterDriverDocumentRequest request, [FromServices] DriverDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RegisterAsync(
            new RegisterDriverDocumentCommand(driverId, request.DocumentType, request.OriginalFileName, request.ContentType, request.FileSize!.Value, request.IssuedAt, request.ExpiresAt),
            cancellationToken);
        return result.ToActionResult(this, document => CreatedAtAction(nameof(Get), new { driverId, documentId = document.Id }, document));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<DriverDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        Guid driverId,
        [FromQuery] string? documentType,
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] DriverDocumentHandler handler,
        CancellationToken cancellationToken) =>
        (await handler.ListAsync(driverId, documentType, status, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("{documentId:guid}")]
    [ProducesResponseType<DriverDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid driverId, Guid documentId, [FromServices] DriverDocumentHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAsync(driverId, documentId, cancellationToken)).ToActionResult(this, Ok);
}
