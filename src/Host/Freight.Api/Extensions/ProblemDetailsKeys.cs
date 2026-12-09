namespace Freight.Api.Extensions;

/// <summary>Names of the extension members FreightPlatform adds to every ProblemDetails response.</summary>
public static class ProblemDetailsKeys
{
    /// <summary>Identifier correlating the response with server logs and traces.</summary>
    public const string TraceId = "traceId";

    /// <summary>Stable, machine-readable error code (from <c>Error.Code</c> or <c>DomainException.Code</c>), when available.</summary>
    public const string ErrorCode = "errorCode";

    /// <summary>Exception type name of an unexpected failure. Development environment only.</summary>
    public const string ExceptionType = "exceptionType";
}
