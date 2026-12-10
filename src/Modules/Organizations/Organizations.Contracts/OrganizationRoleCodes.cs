namespace Organizations.Contracts;

/// <summary>Codes of the organization-scoped roles, as published to other modules (same values as the Organizations domain).</summary>
public static class OrganizationRoleCodes
{
    public const string Owner = "OWNER";
    public const string Admin = "ADMIN";
    public const string Manager = "MANAGER";
    public const string Dispatcher = "DISPATCHER";
    public const string Accountant = "ACCOUNTANT";
    public const string Driver = "DRIVER";
    public const string Member = "MEMBER";

    public static readonly IReadOnlyList<string> All = [Owner, Admin, Manager, Dispatcher, Accountant, Driver, Member];
}
