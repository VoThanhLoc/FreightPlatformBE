using System.Diagnostics;
using Freight.Api.Middleware;

namespace Freight.Api.Extensions;

public static class ErrorHandlingExtensions
{
    /// <summary>
    /// Registers ProblemDetails generation and the global exception handler. Every error response produced by the API
    /// (exceptions, failed results, model validation, empty-body status codes) carries <c>type</c>, <c>title</c>,
    /// <c>status</c>, <c>detail</c> (when available), <c>instance</c> and <c>traceId</c>.
    /// </summary>
    public static IServiceCollection AddApiErrorHandling(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problemDetails = context.ProblemDetails;
            var httpContext = context.HttpContext;

            problemDetails.Instance ??= httpContext.Request.Path;
            problemDetails.Extensions.TryAdd(
                ProblemDetailsKeys.TraceId,
                Activity.Current?.Id ?? httpContext.TraceIdentifier);
        });

        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }

    /// <summary>
    /// Adds the exception handler and status-code-page middleware. Must be the first middleware in the pipeline
    /// so that exceptions thrown by any later middleware are handled.
    /// </summary>
    public static WebApplication UseApiErrorHandling(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        return app;
    }
}
