using Drivers.Application.Common;
using Drivers.Application.Licenses;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// A driver's licence records. Only the driver records, submits and withdraws them; platform operators verify them.
/// Organizations with DRIVERS.LICENSE.READ read them with the licence number masked.
/// </summary>
[ApiController]
[Route("api/drivers/{driverId:guid}/licenses")]
public sealed class DriverLicensesController : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add(Guid driverId, AddLicenseRequest request, [FromServices] LicenseHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.AddAsync(
            new AddLicenseCommand(driverId, request.LicenseClass, request.LicenseNumber, request.IssuedOn!.Value, request.ExpiresOn, request.IssuingAuthority, request.DocumentId),
            cancellationToken);
        return result.ToActionResult(this, license => CreatedAtAction(nameof(Get), new { driverId, licenseId = license.Id }, license));
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<DriverLicenseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid driverId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] LicenseHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListAsync(driverId, status, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("{licenseId:guid}")]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid driverId, Guid licenseId, [FromServices] LicenseHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAsync(driverId, licenseId, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>Submits a draft for platform verification.</summary>
    [HttpPost("{licenseId:guid}/submit")]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Submit(Guid driverId, Guid licenseId, [FromServices] LicenseHandler handler, CancellationToken cancellationToken) =>
        (await handler.SubmitAsync(driverId, licenseId, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>Withdraws a draft or pending record (kept as history).</summary>
    [HttpPost("{licenseId:guid}/withdraw")]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Withdraw(Guid driverId, Guid licenseId, [FromServices] LicenseHandler handler, CancellationToken cancellationToken) =>
        (await handler.WithdrawAsync(driverId, licenseId, cancellationToken)).ToActionResult(this, Ok);
}
