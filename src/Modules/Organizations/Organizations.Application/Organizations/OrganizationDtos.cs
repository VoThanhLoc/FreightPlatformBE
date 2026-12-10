using BuildingBlocks.Application.Results;
using Organizations.Application.Common;
using Organizations.Domain.Common;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.Application.Organizations;

public sealed record CreateOrganizationCommand(string? OrganizationCode, string? OrganizationName, string? OrganizationType, string? TaxCode, string? Email, string? PhoneNumber);

public sealed record UpdateOrganizationCommand(Guid OrganizationId, string? OrganizationName, string? OrganizationType, string? TaxCode, string? Email, string? PhoneNumber);

/// <summary>The caller's membership in the organization: what they may do there.</summary>
public sealed record OrganizationMembershipDto(Guid MemberId, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions)
{
    public static OrganizationMembershipDto From(Guid memberId, IReadOnlyList<string> roleCodes) =>
        new(memberId, roleCodes, OrganizationRolePolicy.PermissionsOf(roleCodes));
}

public sealed record OrganizationDto(
    Guid Id,
    string OrganizationCode,
    string OrganizationName,
    string OrganizationType,
    string? TaxCode,
    string? Email,
    string? PhoneNumber,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    OrganizationMembershipDto Membership)
{
    public static OrganizationDto From(Organization organization, Guid memberId, IReadOnlyList<string> roleCodes) =>
        new(
            organization.Id,
            organization.OrganizationCode,
            organization.OrganizationName,
            EnumCode.ToCode(organization.OrganizationType),
            organization.TaxCode,
            organization.Email,
            organization.PhoneNumber,
            EnumCode.ToCode(organization.Status),
            organization.CreatedAt,
            organization.UpdatedAt,
            OrganizationMembershipDto.From(memberId, roleCodes));
}

public sealed record OrganizationRoleDto(Guid Id, string Code, string Name, string Description, bool IsSystemRole, int Rank, IReadOnlyList<string> Permissions)
{
    public static OrganizationRoleDto From(OrganizationRole role) =>
        new(role.Id, role.Code, role.Name, role.Description, role.IsSystemRole, OrganizationRolePolicy.Ranks.GetValueOrDefault(role.Code), OrganizationRolePolicy.PermissionsOf([role.Code]));
}

internal static class OrganizationInput
{
    public static Result<OrganizationDetails> ParseDetails(string? name, string? type, string? taxCode, string? email, string? phoneNumber)
    {
        if (!EnumCode.TryParse<OrganizationType>(type, out var organizationType))
        {
            return Result.Failure<OrganizationDetails>(OrganizationErrors.TypeInvalid);
        }

        return OrganizationDetails.TryCreate(name, organizationType, taxCode, email, phoneNumber, out var details, out var failure)
            ? Result.Success(details)
            : Result.Failure<OrganizationDetails>(OrganizationErrors.Validation(failure));
    }
}
