using Freight.Api.Controllers.Organizations;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Organizations.Application.Common;
using Organizations.Application.Documents;

namespace Freight.Api.Controllers;

/// <summary>
/// Organization document metadata. File upload is not implemented yet (no storage provider): registered documents stay
/// <c>PENDING_UPLOAD</c>. Verification is a platform operation and is not exposed here.
/// </summary>
[ApiController]
[Route("api/organizations/{organizationId:guid}/documents")]
public sealed class OrganizationDocumentsController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<OrganizationDocumentDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(Guid organizationId, RegisterDocumentRequest request, [FromServices] RegisterDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new RegisterDocumentCommand(organizationId, request.DocumentType, request.OriginalFileName, request.ContentType, request.FileSize!.Value),
            cancellationToken);
        return result.ToActionResult(this, document => CreatedAtAction(nameof(Get), new { organizationId, documentId = document.Id }, document));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<OrganizationDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        Guid organizationId,
        [FromQuery] string? type,
        [FromQuery] string? status,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] DocumentQueriesHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.ListAsync(organizationId, type, status, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{documentId:guid}")]
    [ProducesResponseType<OrganizationDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid organizationId, Guid documentId, [FromServices] DocumentQueriesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetAsync(organizationId, documentId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Archives (withdraws) the document; its metadata is kept.</summary>
    [HttpPost("{documentId:guid}/archive")]
    [ProducesResponseType<OrganizationDocumentDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Archive(Guid organizationId, Guid documentId, [FromServices] ArchiveDocumentHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, documentId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
