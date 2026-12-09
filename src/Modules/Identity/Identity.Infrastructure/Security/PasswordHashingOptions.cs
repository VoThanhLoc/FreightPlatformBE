namespace Identity.Infrastructure.Security;

/// <summary>Bound from <c>Identity:PasswordHashing</c>.</summary>
public sealed class PasswordHashingOptions
{
    public const string SectionName = "Identity:PasswordHashing";

    /// <summary>Lowest accepted BCrypt work factor.</summary>
    public const int MinimumWorkFactor = 10;

    /// <summary>BCrypt work factor (cost). 12 is about 250 ms on current server hardware; raise it as hardware gets faster.</summary>
    public int WorkFactor { get; set; } = 12;
}
