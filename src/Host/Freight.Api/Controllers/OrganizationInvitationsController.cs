using Freight.Api.Controllers.Organizations;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Organizations.Application.Common;
using Organizations.Application.Invitations;

namespace Freight.Api.Controllers;

/// <summary>
/// Organization invitations. No e-mail or SMS is sent yet: creating an invitation returns its token once (delivery
/// <c>NOT_SENT</c>) for the inviter to share. Tokens and token hashes are never listed or logged.
/// </summary>
[ApiController]
public sealed class OrganizationInvitationsController : ControllerBase
{
    [HttpPost("api/organizations/{organizationId:guid}/invitations")]
    [ProducesResponseType<CreatedInvitationDto>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(Guid organizationId, CreateInvitationRequest request, [FromServices] CreateInvitationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateInvitationCommand(organizationId, request.Email, request.PhoneNumber, request.Roles), cancellationToken);

        // The response carries a secret: it must not be stored by browsers or proxies.
        Response.Headers.CacheControl = "no-store";
        return result.ToActionResult(this, created => StatusCode(StatusCodes.Status201Created, created));
    }

    [HttpGet("api/organizations/{organizationId:guid}/invitations")]
    [ProducesResponseType<PagedResult<OrganizationInvitationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid organizationId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, [FromServices] ListInvitationsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, status, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpPost("api/organizations/{organizationId:guid}/invitations/{invitationId:guid}/revoke")]
    [ProducesResponseType<OrganizationInvitationDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Revoke(Guid organizationId, Guid invitationId, [FromServices] RevokeInvitationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, invitationId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Accepts an invitation addressed to the signed-in account's e-mail or phone number.</summary>
    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("api/organization-invitations/accept")]
    [ProducesResponseType<InvitationAcceptedDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Accept(InvitationTokenRequest request, [FromServices] RespondToInvitationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.AcceptAsync(request.Token, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [EnableRateLimiting(RateLimitingExtensions.AuthPolicy)]
    [HttpPost("api/organization-invitations/reject")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reject(InvitationTokenRequest request, [FromServices] RespondToInvitationHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RejectAsync(request.Token, cancellationToken);
        return result.ToActionResult(this, NoContent);
    }
}
