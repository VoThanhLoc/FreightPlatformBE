namespace Organizations.Domain.Roles;

/// <summary>
/// Codes of the organization-scoped roles every organization gets. These are business roles inside one organization and
/// are never stored in Identity's global roles table.
/// </summary>
public static class OrganizationRoleCodes
{
    public const string Owner = "OWNER";
    public const string Admin = "ADMIN";
    public const string Manager = "MANAGER";
    public const string Dispatcher = "DISPATCHER";
    public const string Accountant = "ACCOUNTANT";
    public const string Driver = "DRIVER";
    public const string Member = "MEMBER";

    /// <summary>The default roles, in descending rank order.</summary>
    public static readonly IReadOnlyList<string> All = [Owner, Admin, Manager, Dispatcher, Accountant, Driver, Member];
}
