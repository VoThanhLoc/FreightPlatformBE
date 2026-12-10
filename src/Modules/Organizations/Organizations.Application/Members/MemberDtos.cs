using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;

namespace Organizations.Application.Members;

public sealed record OrganizationMemberDto(
    Guid Id,
    Guid OrganizationId,
    Guid UserId,
    string? FullName,
    string Status,
    IReadOnlyList<string> Roles,
    DateTimeOffset JoinedAt,
    DateTimeOffset? SuspendedAt,
    DateTimeOffset? LeftAt,
    DateTimeOffset UpdatedAt)
{
    public static OrganizationMemberDto From(MemberSummary member, string? fullName) =>
        new(member.MemberId, member.OrganizationId, member.UserId, fullName, EnumCode.ToCode(member.Status), member.RoleCodes,
            member.JoinedAt, member.SuspendedAt, member.LeftAt, member.UpdatedAt);

    public static OrganizationMemberDto From(Organization organization, OrganizationMember member, string? fullName) =>
        From(new MemberSummary(member.Id, member.OrganizationId, member.UserId, member.Status, organization.RoleCodesOf(member),
            member.JoinedAt, member.SuspendedAt, member.LeftAt, member.UpdatedAt), fullName);
}
