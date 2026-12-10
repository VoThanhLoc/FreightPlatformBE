namespace Organizations.Contracts;

/// <summary>Organization status codes, as published to other modules. Only an active organization accepts changes.</summary>
public static class OrganizationStatusCodes
{
    public const string Active = "ACTIVE";
    public const string Suspended = "SUSPENDED";
    public const string Closed = "CLOSED";
}
