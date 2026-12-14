using System.Threading.RateLimiting;
using Freight.Api.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freight.Api.Extensions;

public static class RateLimitingExtensions
{
    /// <summary>Policy for anonymous authentication endpoints (register, login, refresh, logout), password change and
    /// token-bearing endpoints (organization invitation accept/reject).</summary>
    public const string AuthPolicy = "auth";

    /// <summary>Policy for the party lookups (user lookup, organization directory).</summary>
    public const string LookupPolicy = "lookup";

    /// <summary>
    /// Fixed-window limits, rejected with 429 ProblemDetails:
    /// <list type="bullet">
    /// <item><see cref="AuthPolicy"/> per client IP (configuration <c>RateLimiting:Auth</c>), mitigating credential stuffing,
    /// registration enumeration and token guessing.</item>
    /// <item><see cref="LookupPolicy"/> per authenticated user (configuration <c>RateLimiting:Lookup</c>, default 30 per
    /// minute), limiting how fast one account can probe identifiers or page through the directory
    /// (<see cref="LookupPartitionKey"/>).</item>
    /// </list>
    /// Behind a reverse proxy, configure forwarded headers so the client IP is the real one.
    /// </summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var permitLimit = configuration.GetValue("RateLimiting:Auth:PermitLimit", 10);
        var window = TimeSpan.FromSeconds(configuration.GetValue("RateLimiting:Auth:WindowSeconds", 60));
        var lookupPermitLimit = configuration.GetValue("RateLimiting:Lookup:PermitLimit", 30);
        var lookupWindow = TimeSpan.FromSeconds(configuration.GetValue("RateLimiting:Lookup:WindowSeconds", 60));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(AuthPolicy, httpContext => RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permitLimit, Window = window, QueueLimit = 0 }));
            options.AddPolicy(LookupPolicy, httpContext => RateLimitPartition.GetFixedWindowLimiter(
                LookupPartitionKey(httpContext),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = lookupPermitLimit, Window = lookupWindow, QueueLimit = 0 }));

            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var problemDetails = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problemDetails.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = new ProblemDetails
                    {
                        // ASP.NET Core has no default type/title for 429, so they are set explicitly.
                        Type = "https://tools.ietf.org/html/rfc6585#section-4",
                        Title = "Too Many Requests",
                        Status = StatusCodes.Status429TooManyRequests,
                        Detail = "Too many requests. Try again later.",
                    },
                });
            };
        });

        return services;
    }

    /// <summary>
    /// The lookup partition: <c>user:{id}</c> for an authenticated caller (authentication runs before rate limiting, so the
    /// id comes from the validated access token and its live session), <c>anonymous:{ip}</c> otherwise. Anonymous requests
    /// never share an authenticated user's partition and are limited per IP (they are then refused with 401 anyway).
    /// </summary>
    public static string LookupPartitionKey(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        return httpContext.User.Identity?.IsAuthenticated == true && httpContext.User.GetUserId() is { } userId
            ? $"user:{userId:N}"
            : $"anonymous:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
    }
}
