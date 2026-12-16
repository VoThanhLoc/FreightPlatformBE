using Freight.Api.Controllers.Vehicles;
using Freight.Api.Extensions;
using Identity.Domain.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Application.Inspections;
using Vehicles.Application.Ownerships;
using Vehicles.Application.Verification;

namespace Freight.Api.Controllers;

/// <summary>
/// Platform review of ownership claims, operating agreements and inspection records. Global <c>PLATFORM_ADMIN</c> only;
/// a reviewer cannot review a record they requested or are (through an organization) party to. This is a review of the
/// submitted data and document references: no file is attached until document storage exists.
/// </summary>
[ApiController]
[Route("api/platform/vehicle-verifications")]
[Authorize(Roles = SystemRoles.PlatformAdmin)]
public sealed class VehicleVerificationsController : ControllerBase
{
    [HttpGet("ownerships")]
    [ProducesResponseType<PagedResult<PendingVerificationDto<OwnershipDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingOwnerships([FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListPendingOwnershipsAsync(page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("operating-agreements")]
    [ProducesResponseType<PagedResult<AgreementReviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingAgreements([FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListPendingAgreementsAsync(page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpGet("inspections")]
    [ProducesResponseType<PagedResult<PendingVerificationDto<InspectionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PendingInspections([FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ListPendingInspectionsAsync(page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/ownerships/{ownershipId:guid}/verify")]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyOwnership(Guid vehicleId, Guid ownershipId, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.VerifyOwnershipAsync(vehicleId, ownershipId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/ownerships/{ownershipId:guid}/reject")]
    [ProducesResponseType<OwnershipDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectOwnership(Guid vehicleId, Guid ownershipId, ReasonRequest request, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.RejectOwnershipAsync(vehicleId, ownershipId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>One agreement for review, in any status (no vehicle or agreement relation needed).</summary>
    [HttpGet("vehicles/{vehicleId:guid}/operating-agreements/{agreementId:guid}")]
    [ProducesResponseType<AgreementReviewDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAgreement(Guid vehicleId, Guid agreementId, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAgreementForReviewAsync(vehicleId, agreementId, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>The recorded history of one agreement, oldest first, in any status (no vehicle or agreement relation needed).</summary>
    [HttpGet("vehicles/{vehicleId:guid}/operating-agreements/{agreementId:guid}/history")]
    [ProducesResponseType<PagedResult<AgreementHistoryEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAgreementHistory(Guid vehicleId, Guid agreementId, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAgreementHistoryForReviewAsync(vehicleId, agreementId, page, pageSize, cancellationToken)).ToActionResult(this, Ok);

    /// <summary>
    /// Whether verify would currently accept the agreement and, if not, why: a snapshot judged on the agreement and its vehicle
    /// only (not on the reviewer; see <c>canReview</c>). Read only. Verify stays the authority and can still refuse.
    /// </summary>
    [HttpGet("vehicles/{vehicleId:guid}/operating-agreements/{agreementId:guid}/verification-eligibility")]
    [ProducesResponseType<AgreementVerificationEligibilityDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAgreementVerificationEligibility(Guid vehicleId, Guid agreementId, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.GetAgreementVerificationEligibilityAsync(vehicleId, agreementId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/operating-agreements/{agreementId:guid}/verify")]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyAgreement(Guid vehicleId, Guid agreementId, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.VerifyAgreementAsync(vehicleId, agreementId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/operating-agreements/{agreementId:guid}/reject")]
    [ProducesResponseType<AgreementDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectAgreement(Guid vehicleId, Guid agreementId, ReasonRequest request, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.RejectAgreementAsync(vehicleId, agreementId, request.Reason, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/inspections/{inspectionId:guid}/approve")]
    [ProducesResponseType<InspectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApproveInspection(Guid vehicleId, Guid inspectionId, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.ApproveInspectionAsync(vehicleId, inspectionId, cancellationToken)).ToActionResult(this, Ok);

    [HttpPost("vehicles/{vehicleId:guid}/inspections/{inspectionId:guid}/reject")]
    [ProducesResponseType<InspectionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RejectInspection(Guid vehicleId, Guid inspectionId, ReasonRequest request, [FromServices] VerificationHandler handler, CancellationToken cancellationToken) =>
        (await handler.RejectInspectionAsync(vehicleId, inspectionId, request.Reason, cancellationToken)).ToActionResult(this, Ok);
}
