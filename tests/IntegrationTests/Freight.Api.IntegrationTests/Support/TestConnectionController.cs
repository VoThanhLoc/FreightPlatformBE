using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.IntegrationTests.Support;

/// <summary>Test-only endpoint reporting what the pipeline believes about the connection (after forwarded headers).</summary>
[ApiController]
[AllowAnonymous]
[Route("_test/connection")]
public sealed class TestConnectionController : ControllerBase
{
    public sealed record ConnectionDto(string Scheme, string? RemoteIp, string Host, bool IsHttps);

    [HttpGet]
    public ConnectionDto Get() =>
        new(Request.Scheme, HttpContext.Connection.RemoteIpAddress?.ToString(), Request.Host.Value ?? string.Empty, Request.IsHttps);
}
