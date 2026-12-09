namespace BuildingBlocks.Application.Results;

/// <summary>
/// Describes an expected, non-exceptional failure of an application operation.
/// </summary>
public sealed record Error
{
    /// <param name="code">Stable, machine-readable code, for example <c>"Shipment.NotFound"</c>.</param>
    /// <param name="message">Human-readable description.</param>
    /// <param name="type">Failure category used for transport-level mapping.</param>
    public Error(string code, string message, ErrorType type = ErrorType.Failure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Code = code;
        Message = message;
        Type = type;
    }

    public string Code { get; }

    public string Message { get; }

    public ErrorType Type { get; }

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}
