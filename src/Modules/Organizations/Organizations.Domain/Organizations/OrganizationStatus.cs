namespace Organizations.Domain.Organizations;

/// <summary>
/// Organization lifecycle: <c>Active ⇄ Suspended</c>, and <c>Active | Suspended → Closed</c> (terminal).
/// Only an <see cref="Active"/> organization accepts changes; suspended and closed organizations stay readable by members.
/// </summary>
public enum OrganizationStatus
{
    Active = 1,

    /// <summary>Blocked by the platform (for example pending a compliance review).</summary>
    Suspended = 2,

    /// <summary>Permanently closed. Terminal.</summary>
    Closed = 3,
}
