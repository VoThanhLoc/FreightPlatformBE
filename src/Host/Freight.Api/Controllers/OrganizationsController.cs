using Freight.Api.Controllers.Organizations;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Organizations.Application.Common;
using Organizations.Application.Organizations;

namespace Freight.Api.Controllers;

/// <summary>
/// Organizations of the signed-in user. Every action requires authentication; access to a specific organization is
/// checked by the use case against the caller's own membership and roles there (404 when not a member, 403 when the
/// roles lack the permission), never from ids in the request alone.
/// </summary>
[ApiController]
[Route("api/organizations")]
public sealed class OrganizationsController : ControllerBase
{
    /// <summary>Creates an organization; the caller becomes its OWNER.</summary>
    [HttpPost]
    [ProducesResponseType<OrganizationDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateOrganizationRequest request, [FromServices] CreateOrganizationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new CreateOrganizationCommand(request.OrganizationCode, request.OrganizationName, request.OrganizationType, request.TaxCode, request.Email, request.PhoneNumber),
            cancellationToken);
        return result.ToActionResult(this, organization => CreatedAtAction(nameof(Get), new { organizationId = organization.Id }, organization));
    }

    /// <summary>Organizations in which the caller is an active member.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<OrganizationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMine([FromQuery] string? type, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] ListMyOrganizationsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(type, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{organizationId:guid}")]
    [ProducesResponseType<OrganizationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid organizationId, [FromServices] GetOrganizationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpPut("{organizationId:guid}")]
    [ProducesResponseType<OrganizationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid organizationId, UpdateOrganizationRequest request, [FromServices] UpdateOrganizationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new UpdateOrganizationCommand(organizationId, request.OrganizationName, request.OrganizationType, request.TaxCode, request.Email, request.PhoneNumber),
            cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>The organization's roles with rank and permissions.</summary>
    [HttpGet("{organizationId:guid}/roles")]
    [ProducesResponseType<IReadOnlyList<OrganizationRoleDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRoles(Guid organizationId, [FromServices] ListOrganizationRolesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
