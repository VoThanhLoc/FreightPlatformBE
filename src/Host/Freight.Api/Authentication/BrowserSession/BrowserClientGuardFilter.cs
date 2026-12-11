using BuildingBlocks.Application.Results;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Freight.Api.Authentication.BrowserSession;

/// <summary>
/// CSRF and origin guard of the cookie-carrying authentication endpoints. Runs as a resource filter, i.e. before model
/// binding, validation and the use case, so a refused request reads no body, touches no session and gets no cookie.
/// <para>Native mode (no <see cref="BrowserClient.HeaderName"/> header) passes untouched: it never reads the cookie, so a
/// forged cross-site request in native mode carries no usable credential.</para>
/// <para>Browser mode is accepted only when every check holds, in this order:</para>
/// <list type="number">
/// <item>The marker is exactly <c>browser</c> (one value), else 400 <c>Auth.ClientModeInvalid</c>.</item>
/// <item><c>Content-Type</c> is <c>application/json</c>, else 415 <c>Auth.BrowserContentTypeInvalid</c>. HTML forms
/// can only send form or text bodies; JSON plus a custom header always requires a CORS preflight, which this API never
/// grants.</item>
/// <item><c>Sec-Fetch-Site</c>, when the browser sends it, is <c>same-origin</c>, else 403.</item>
/// <item><c>Origin</c> is present (browsers always send it on POST) and exactly equals one of
/// <see cref="BrowserSessionOptions.AllowedOrigins"/>, else 403 <c>Auth.BrowserOriginNotAllowed</c>. The value is the
/// browser-controlled request header itself; no forwarded or host header is consulted.</item>
/// </list>
/// </summary>
internal sealed partial class BrowserClientGuardFilter(
    IOptions<BrowserSessionOptions> options,
    ProblemDetailsFactory problemDetailsFactory,
    ILogger<BrowserClientGuardFilter> logger) : IAsyncResourceFilter
{
    private const string SecFetchSite = "Sec-Fetch-Site";

    private readonly HashSet<string> _allowedOrigins = new(options.Value.AllowedOrigins ?? [], StringComparer.Ordinal);

    public Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var request = context.HttpContext.Request;
        if (!request.Headers.TryGetValue(BrowserClient.HeaderName, out var mode))
        {
            return next();
        }

        var refusal = Check(request, mode);
        if (refusal is null)
        {
            return next();
        }

        LogRefused(request.Path, refusal.Value.Reason, request.Headers.Origin.ToString());
        context.Result = refusal.Value.Result;
        return Task.CompletedTask;
    }

    private (IActionResult Result, string Reason)? Check(HttpRequest request, Microsoft.Extensions.Primitives.StringValues mode)
    {
        if (mode.Count != 1 || !string.Equals(mode[0], BrowserClient.HeaderValue, StringComparison.Ordinal))
        {
            return (Problem(request.HttpContext, BrowserSessionErrors.ClientModeInvalid), "invalid client marker");
        }

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType)
            || !string.Equals(mediaType.MediaType.Value, "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return (Problem(request.HttpContext, StatusCodes.Status415UnsupportedMediaType, BrowserSessionErrors.ContentTypeInvalidCode, BrowserSessionErrors.ContentTypeInvalidMessage),
                "content type is not application/json");
        }

        if (request.Headers.TryGetValue(SecFetchSite, out var fetchSite)
            && (fetchSite.Count != 1 || !string.Equals(fetchSite[0], "same-origin", StringComparison.Ordinal)))
        {
            return (Problem(request.HttpContext, BrowserSessionErrors.OriginNotAllowed), "Sec-Fetch-Site is not same-origin");
        }

        var origin = request.Headers.Origin;
        if (origin.Count != 1 || origin[0] is not { } value || !_allowedOrigins.Contains(value))
        {
            return (Problem(request.HttpContext, BrowserSessionErrors.OriginNotAllowed), origin.Count == 0 ? "Origin header missing" : "Origin not allowed");
        }

        return null;
    }

    private ObjectResult Problem(HttpContext httpContext, Error error) =>
        Problem(httpContext, ResultHttpMapper.GetStatusCode(error.Type), error.Code, error.Message);

    private ObjectResult Problem(HttpContext httpContext, int statusCode, string code, string detail)
    {
        var problem = problemDetailsFactory.CreateProblemDetails(httpContext, statusCode, detail: detail);
        problem.Extensions[ProblemDetailsKeys.ErrorCode] = code;
        return new ObjectResult(problem) { StatusCode = statusCode, ContentTypes = { "application/problem+json" } };
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Browser-mode authentication request to {Path} refused: {Reason} (Origin: {Origin})")]
    private partial void LogRefused(PathString path, string reason, string origin);
}
