using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.IntegrationTests.Support;

/// <summary>Test-only endpoint protected by a global role, to verify role authorization uses current (not stale) roles.</summary>
[ApiController]
[Route("_test/authorization")]
public sealed class TestAuthorizationController : ControllerBase
{
    [Authorize(Roles = "PLATFORM_ADMIN")]
    [HttpGet("platform-admin")]
    public IActionResult PlatformAdminOnly() => NoContent();
}
