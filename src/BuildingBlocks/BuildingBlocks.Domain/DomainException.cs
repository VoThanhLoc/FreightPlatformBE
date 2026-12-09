namespace BuildingBlocks.Domain;

/// <summary>
/// Thrown when a domain rule or invariant is violated. Carries a stable, machine-readable <see cref="Code"/>
/// (for example <c>"Shipment.AlreadyDelivered"</c>) in addition to a human-readable message.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Code = code;
    }

    public DomainException(string code, string message, Exception innerException)
        : base(message, innerException)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        Code = code;
    }

    /// <summary>Stable error code identifying the violated rule.</summary>
    public string Code { get; }
}
