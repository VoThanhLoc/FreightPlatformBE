using BuildingBlocks.Application.Results;

namespace Freight.Api.Extensions;

/// <summary>
/// The single mapping from application <see cref="ErrorType"/> to HTTP status code.
/// </summary>
public static class ResultHttpMapper
{
    /// <remarks>
    /// <list type="bullet">
    /// <item><see cref="ErrorType.Validation"/> → 400 Bad Request</item>
    /// <item><see cref="ErrorType.Unauthorized"/> → 401 Unauthorized</item>
    /// <item><see cref="ErrorType.Forbidden"/> → 403 Forbidden</item>
    /// <item><see cref="ErrorType.NotFound"/> → 404 Not Found</item>
    /// <item><see cref="ErrorType.Conflict"/> → 409 Conflict</item>
    /// <item><see cref="ErrorType.Failure"/> → 422 Unprocessable Entity (expected business failure, same as a domain rule violation)</item>
    /// <item>Any undefined value → 500 Internal Server Error, so an unmapped category is never reported as a client error.</item>
    /// </list>
    /// </remarks>
    public static int GetStatusCode(ErrorType errorType) => errorType switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorType.Forbidden => StatusCodes.Status403Forbidden,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Failure => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status500InternalServerError,
    };
}
