using Freight.Api.Authorization;
using Freight.Api.Extensions;
using Identity.Application.Users;
using Identity.Domain.Roles;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Controllers;

/// <summary>Administrative user access. Requires the <c>IDENTITY.USER.READ</c> permission (granted to PLATFORM_ADMIN).</summary>
[ApiController]
[Route("api/identity/users")]
[HasPermission(IdentityPermissions.UserRead)]
public sealed class IdentityUsersController : ControllerBase
{
    [HttpGet("{userId:guid}")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid userId, [FromServices] GetUserHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(userId, cancellationToken);
        return result.ToActionResult(this, Ok);
    }
}
