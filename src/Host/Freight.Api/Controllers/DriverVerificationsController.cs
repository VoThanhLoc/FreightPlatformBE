using Drivers.Application.Common;
using Drivers.Application.Licenses;
using Drivers.Application.Profiles;
using Drivers.Application.Verification;
using Freight.Api.Controllers.Drivers;
using Freight.Api.Extensions;
using Identity.Domain.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>
/// Platform review of driver licences and driver suspension. Global <c>PLATFORM_ADMIN</c> only; a reviewer cannot review
/// themself or a driver affiliated with an organization they belong to. The review covers the submitted data and document
/// references: no file is attached until document storage exists.
/// </summary>
[ApiController]
[Route("api/platform/driver-verifications")]
[Authorize(Roles = SystemRoles.PlatformAdmin)]
public sealed class DriverVerificationsController : ControllerBase
{
    [HttpGet("licenses")]
    [ProducesResponseType<PagedResult<PendingLicenseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingLicenses([FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] DriverVerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListPendingLicensesAsync(page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("drivers/{driverId:guid}/licenses/{licenseId:guid}/verify")]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyLicense(Guid driverId, Guid licenseId, [FromServices] DriverVerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.VerifyLicenseAsync(driverId, licenseId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("drivers/{driverId:guid}/licenses/{licenseId:guid}/reject")]
    [ProducesResponseType<DriverLicenseDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectLicense(Guid driverId, Guid licenseId, DriverReasonRequest request, [FromServices] DriverVerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.RejectLicenseAsync(driverId, licenseId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>Suspends the driver and ends their assignments.</summary>
    [HttpPost("drivers/{driverId:guid}/suspend")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Suspend(Guid driverId, DriverReasonRequest request, [FromServices] DriverVerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.SuspendDriverAsync(driverId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("drivers/{driverId:guid}/reinstate")]
    [ProducesResponseType<DriverDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reinstate(Guid driverId, [FromServices] DriverVerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ReinstateDriverAsync(driverId, cancellationToken)).ToActionResult(this, Ok);
}
