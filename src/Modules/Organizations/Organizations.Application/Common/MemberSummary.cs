using Organizations.Domain.Members;

namespace Organizations.Application.Common;

/// <summary>A membership with its role codes (highest rank first).</summary>
public sealed record MemberSummary(
    Guid MemberId,
    Guid OrganizationId,
    Guid UserId,
    OrganizationMemberStatus Status,
    IReadOnlyList<string> RoleCodes,
    DateTimeOffset JoinedAt,
    DateTimeOffset? SuspendedAt,
    DateTimeOffset? LeftAt,
    DateTimeOffset UpdatedAt);
