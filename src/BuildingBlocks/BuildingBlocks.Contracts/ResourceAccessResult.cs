namespace BuildingBlocks.Contracts;

/// <summary>
/// A module's answer to "may the current user act on this resource?", for the host or another module. A denial carries
/// the owning module's stable error code and client-safe message, so the caller reports it unchanged instead of
/// re-deciding visibility or status codes itself.
/// </summary>
public sealed record ResourceAccessResult
{
    private ResourceAccessResult(ResourceAccessOutcome outcome, string? errorCode, string? errorMessage)
    {
        Outcome = outcome;
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
    }

    public static ResourceAccessResult Allowed { get; } = new(ResourceAccessOutcome.Allowed, null, null);

    public ResourceAccessOutcome Outcome { get; }

    /// <summary>The owning module's error code; null when allowed.</summary>
    public string? ErrorCode { get; }

    /// <summary>The owning module's client-safe message; null when allowed.</summary>
    public string? ErrorMessage { get; }

    public bool IsAllowed => Outcome == ResourceAccessOutcome.Allowed;

    public static ResourceAccessResult Denied(ResourceAccessOutcome outcome, string errorCode, string errorMessage)
    {
        if (outcome == ResourceAccessOutcome.Allowed || !Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "A denial needs a denying outcome.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new ResourceAccessResult(outcome, errorCode, errorMessage);
    }
}
