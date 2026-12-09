namespace Identity.Infrastructure.Persistence;

/// <summary>
/// Fixed identifiers of reference data seeded by migrations. No user accounts are seeded: the first platform administrator
/// is granted <c>PLATFORM_ADMIN</c> explicitly (see docs/identity).
/// </summary>
public static class IdentitySeedData
{
    public static readonly DateTimeOffset SeededAt = new(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid PlatformAdminRoleId = new("0193a8c0-0000-7000-8000-000000000001");

    public static readonly Guid UserReadPermissionId = new("0193a8c0-0000-7000-8000-000000000101");
}
