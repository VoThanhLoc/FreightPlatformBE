namespace Organizations.Application;

/// <summary>Organizations module settings. Bound from configuration section <c>Organizations</c>.</summary>
public sealed class OrganizationsOptions
{
    public const string SectionName = "Organizations";

    /// <summary>How long an invitation can be accepted. Between 1 hour and 30 days.</summary>
    public TimeSpan InvitationLifetime { get; set; } = TimeSpan.FromDays(7);
}
