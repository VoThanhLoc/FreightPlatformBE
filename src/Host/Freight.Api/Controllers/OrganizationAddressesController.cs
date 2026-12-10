using Freight.Api.Controllers.Organizations;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Organizations.Application.Addresses;
using Organizations.Application.Common;

namespace Freight.Api.Controllers;

/// <summary>Organization addresses (registered, office, warehouse, other). Any number per organization, one REGISTERED.</summary>
[ApiController]
[Route("api/organizations/{organizationId:guid}/addresses")]
public sealed class OrganizationAddressesController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<OrganizationAddressDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid organizationId, AddressRequest request, [FromServices] ManageAddressHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.AddAsync(organizationId, ToInput(request), cancellationToken);
        return result.ToActionResult(this, address => CreatedAtAction(nameof(Get), new { organizationId, addressId = address.Id }, address));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<OrganizationAddressDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid organizationId, [FromQuery] string? type, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] AddressQueriesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.ListAsync(organizationId, type, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("{addressId:guid}")]
    [ProducesResponseType<OrganizationAddressDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid organizationId, Guid addressId, [FromServices] AddressQueriesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.GetAsync(organizationId, addressId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpPut("{addressId:guid}")]
    [ProducesResponseType<OrganizationAddressDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid organizationId, Guid addressId, AddressRequest request, [FromServices] ManageAddressHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.UpdateAsync(organizationId, addressId, ToInput(request), cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpDelete("{addressId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid organizationId, Guid addressId, [FromServices] ManageAddressHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.DeleteAsync(organizationId, addressId, cancellationToken);
        return result.ToActionResult(this, NoContent);
    }

    private static AddressInput ToInput(AddressRequest request) =>
        new(request.AddressType, request.Label, request.AddressLine1, request.AddressLine2, request.Ward, request.District, request.City,
            request.PostalCode, request.CountryCode, request.ContactName, request.ContactPhone, request.Latitude, request.Longitude);
}
