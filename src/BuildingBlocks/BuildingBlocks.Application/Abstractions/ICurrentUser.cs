namespace BuildingBlocks.Application.Abstractions;

/// <summary>
/// The user on whose behalf the current operation runs. Implemented by the host (for example from the HTTP
/// request's claims), so application code stays independent of ASP.NET Core.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The authenticated user's identifier, or <see langword="null"/> for anonymous callers.</summary>
    Guid? UserId { get; }

    /// <summary>True when the caller has been authenticated.</summary>
    bool IsAuthenticated { get; }
}
