using Drivers.Domain.Common;
using Drivers.Domain.Drivers;

namespace Drivers.Application.Profiles;

/// <summary>
/// A driver profile as the caller may see it. <see cref="FullName"/> comes from Identity. <see cref="StatusReason"/> is
/// shown to the driver only. <see cref="Relation"/>: <c>SELF</c> or <c>ORGANIZATION</c>.
/// </summary>
public sealed record DriverDto(
    Guid Id,
    string DriverCode,
    Guid UserId,
    string? FullName,
    string Status,
    string? StatusReason,
    int? ProfessionalSinceYear,
    string? HomeBase,
    string Relation,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public const string SelfRelation = "SELF";
    public const string OrganizationRelation = "ORGANIZATION";

    public static DriverDto From(Driver driver, string? fullName, bool isSelf)
    {
        ArgumentNullException.ThrowIfNull(driver);
        return new DriverDto(
            driver.Id, driver.DriverCode, driver.UserId, fullName, EnumCode.ToCode(driver.Status), isSelf ? driver.StatusReason : null,
            driver.ProfessionalSinceYear, driver.HomeBase, isSelf ? SelfRelation : OrganizationRelation, driver.CreatedAt, driver.UpdatedAt);
    }
}
