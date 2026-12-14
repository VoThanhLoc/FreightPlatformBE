namespace BuildingBlocks.Contracts;

/// <summary>The kind of answer a module gives when asked whether the current user may act on one of its resources.</summary>
public enum ResourceAccessOutcome
{
    Allowed = 0,

    /// <summary>The resource does not exist or is hidden from the caller (the owning module does not reveal which).</summary>
    NotFound = 1,

    /// <summary>The caller is related to the resource but lacks the required permission.</summary>
    Forbidden = 2,

    /// <summary>The caller holds the permission, but a business rule refuses the action (for example an inactive party).</summary>
    Rejected = 3,
}
