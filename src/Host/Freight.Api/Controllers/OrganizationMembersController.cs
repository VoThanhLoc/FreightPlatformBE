using Freight.Api.Controllers.Organizations;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Organizations.Application.Common;
using Organizations.Application.Members;

namespace Freight.Api.Controllers;

/// <summary>Members, their roles and ownership of an organization. Authorization is organization-scoped (see docs/business/organizations.md).</summary>
[ApiController]
[Route("api/organizations/{organizationId:guid}")]
public sealed class OrganizationMembersController : ControllerBase
{
    [HttpGet("members")]
    [ProducesResponseType<PagedResult<OrganizationMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        Guid organizationId,
        [FromQuery] string? status,
        [FromQuery] string? role,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromServices] ListMembersHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, status, role, page, pageSize, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpGet("members/{memberId:guid}")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid organizationId, Guid memberId, [FromServices] GetMemberHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, memberId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpPost("members/{memberId:guid}/suspend")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Suspend(Guid organizationId, Guid memberId, [FromServices] ChangeMemberStatusHandler handler, CancellationToken cancellationToken) =>
        ChangeStatusAsync(organizationId, memberId, MemberStatusChange.Suspend, handler, cancellationToken);

    [HttpPost("members/{memberId:guid}/reactivate")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Reactivate(Guid organizationId, Guid memberId, [FromServices] ChangeMemberStatusHandler handler, CancellationToken cancellationToken) =>
        ChangeStatusAsync(organizationId, memberId, MemberStatusChange.Reactivate, handler, cancellationToken);

    /// <summary>Removes the member. The membership is kept as history with status REMOVED.</summary>
    [HttpDelete("members/{memberId:guid}")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public Task<IActionResult> Remove(Guid organizationId, Guid memberId, [FromServices] ChangeMemberStatusHandler handler, CancellationToken cancellationToken) =>
        ChangeStatusAsync(organizationId, memberId, MemberStatusChange.Remove, handler, cancellationToken);

    /// <summary>Assigns a role (idempotent). OWNER cannot be assigned: use the ownership transfer.</summary>
    [HttpPut("members/{memberId:guid}/roles/{roleCode}")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AssignRole(Guid organizationId, Guid memberId, string roleCode, [FromServices] MemberRolesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.AssignAsync(organizationId, memberId, roleCode, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    [HttpDelete("members/{memberId:guid}/roles/{roleCode}")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RemoveRole(Guid organizationId, Guid memberId, string roleCode, [FromServices] MemberRolesHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.RemoveAsync(organizationId, memberId, roleCode, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    /// <summary>Transfers OWNER to another active member (OWNER only); the previous owner becomes ADMIN.</summary>
    [HttpPost("ownership-transfer")]
    [ProducesResponseType<OrganizationMemberDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TransferOwnership(Guid organizationId, TransferOwnershipRequest request, [FromServices] TransferOwnershipHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, request.NewOwnerMemberId!.Value, cancellationToken);
        return result.ToActionResult(this, Ok);
    }

    private async Task<IActionResult> ChangeStatusAsync(Guid organizationId, Guid memberId, MemberStatusChange change, ChangeMemberStatusHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(organizationId, memberId, change, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
