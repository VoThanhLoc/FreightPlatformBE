using BuildingBlocks.Domain;
using Freight.Api.Extensions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Freight.Api.Middleware;

/// <summary>
/// Converts exceptions that escape the request pipeline into ProblemDetails responses.
/// </summary>
/// <remarks>
/// Mapping:
/// <list type="bullet">
/// <item><see cref="DomainException"/> → 422 Unprocessable Entity, with <c>errorCode</c> and the domain message (domain messages are client-safe by convention).</item>
/// <item><see cref="BadHttpRequestException"/> → its own status code (for example 400 or 413), with a generic detail.</item>
/// <item>Any other exception → 500 Internal Server Error, with a generic detail.</item>
/// </list>
/// Requests aborted by the client are handled by the built-in exception handler middleware before this handler runs
/// (logged at Debug, status 499) and never reach it. Unexpected exceptions are logged here exactly once; .NET 10 suppresses
/// the middleware's own diagnostics for exceptions handled by an <see cref="IExceptionHandler"/>.
/// Exception messages and stack traces of unexpected exceptions are never written to the response.
/// </remarks>
internal sealed partial class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private const string UnexpectedErrorDetail = "An unexpected error occurred. Quote the traceId when contacting support.";
    private const string BadRequestDetail = "The request could not be processed.";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problemDetails = exception switch
        {
            DomainException domainException => HandleDomainException(domainException),
            BadHttpRequestException badRequest => HandleBadRequest(badRequest),
            _ => HandleUnexpected(exception),
        };

        httpContext.Response.StatusCode = problemDetails.Status!.Value;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problemDetails,
            Exception = exception,
        });
    }

    private ProblemDetails HandleDomainException(DomainException exception)
    {
        LogDomainRuleViolation(exception.Code, exception.Message);

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Detail = exception.Message,
        };
        problemDetails.Extensions[ProblemDetailsKeys.ErrorCode] = exception.Code;
        return problemDetails;
    }

    private ProblemDetails HandleBadRequest(BadHttpRequestException exception)
    {
        LogBadRequest(exception.StatusCode, exception.Message);

        return new ProblemDetails
        {
            Status = exception.StatusCode,
            Detail = BadRequestDetail,
        };
    }

    private ProblemDetails HandleUnexpected(Exception exception)
    {
        LogUnexpectedException(exception);

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Detail = UnexpectedErrorDetail,
        };

        if (environment.IsDevelopment())
        {
            // Type name only: exception messages can contain connection strings, SQL or other secrets.
            problemDetails.Extensions[ProblemDetailsKeys.ExceptionType] = exception.GetType().FullName;
        }

        return problemDetails;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Domain rule violated: {ErrorCode} - {ErrorMessage}")]
    private partial void LogDomainRuleViolation(string errorCode, string errorMessage);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Bad HTTP request ({StatusCode}): {Reason}")]
    private partial void LogBadRequest(int statusCode, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing the request")]
    private partial void LogUnexpectedException(Exception exception);
}
