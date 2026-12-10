using BuildingBlocks.Domain;
using Organizations.Domain.Common;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;

namespace Organizations.UnitTests.Domain;

public sealed class OrganizationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Creator = Guid.CreateVersion7();

    internal static OrganizationDetails Details(string name = "Saigon Logistics", OrganizationType type = OrganizationType.TransportCompany)
    {
        Assert.True(OrganizationDetails.TryCreate(name, type, " 0301234567 ", "Ops@SaigonLogistics.vn", "+84 28 1234 5678", out var details, out var failure), failure?.Code);
        return details!;
    }

    internal static Organization NewOrganization() => Organization.Create("sgn-logistics", Details(), Creator, Now);

    [Fact]
    public void Create_adds_default_roles_and_the_creator_as_active_owner()
    {
        var organization = NewOrganization();

        Assert.Equal("SGN-LOGISTICS", organization.OrganizationCode);
        Assert.Equal(OrganizationStatus.Active, organization.Status);
        Assert.Equal(OrganizationRoleCodes.All, organization.Roles.Select(r => r.Code));
        Assert.All(organization.Roles, r => Assert.True(r.IsSystemRole));
        Assert.All(organization.Roles, r => Assert.Equal(organization.Id, r.OrganizationId));

        var owner = Assert.Single(organization.Members);
        Assert.Equal(Creator, owner.UserId);
        Assert.Equal(OrganizationMemberStatus.Active, owner.Status);
        Assert.Equal([OrganizationRoleCodes.Owner], organization.RoleCodesOf(owner));
        Assert.Equal(Creator, Assert.Single(owner.Roles).AssignedByUserId);
        Assert.Equal(1, organization.CountActiveOwners());
    }

    [Fact]
    public void Details_are_normalized()
    {
        var organization = NewOrganization();

        Assert.Equal("0301234567", organization.TaxCode);
        Assert.Equal("ops@saigonlogistics.vn", organization.Email);
        Assert.Equal("+842812345678", organization.PhoneNumber);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("-abc")]
    [InlineData("abc-")]
    [InlineData("ab--c")]
    [InlineData("abc def")]
    [InlineData("abc_def")]
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_codes_are_rejected(string? code)
    {
        Assert.Null(Organization.NormalizeCode(code));
        var exception = Assert.Throws<DomainException>(() => Organization.Create(code!, Details(), Creator, Now));
        Assert.Equal("Organization.CodeInvalid", exception.Code);
    }

    [Fact]
    public void Code_is_trimmed_and_upper_cased() => Assert.Equal("ACME-01", Organization.NormalizeCode("  acme-01 "));

    [Theory]
    [InlineData("A", OrganizationType.Shipper, null, null, null, "Organization.NameInvalid")]
    [InlineData("Acme", (OrganizationType)42, null, null, null, "Organization.TypeInvalid")]
    [InlineData("Acme", OrganizationType.Shipper, "12", null, null, "Organization.TaxCodeInvalid")]
    [InlineData("Acme", OrganizationType.Shipper, "12345$", null, null, "Organization.TaxCodeInvalid")]
    [InlineData("Acme", OrganizationType.Shipper, null, "not-an-email", null, "Organization.EmailInvalid")]
    [InlineData("Acme", OrganizationType.Shipper, null, null, "0901234567", "Organization.PhoneNumberInvalid")]
    public void Invalid_details_are_reported(string name, OrganizationType type, string? taxCode, string? email, string? phone, string code)
    {
        Assert.False(OrganizationDetails.TryCreate(name, type, taxCode, email, phone, out var details, out var failure));
        Assert.Null(details);
        Assert.Equal(code, failure!.Code);
    }

    [Fact]
    public void Ensure_default_roles_is_idempotent()
    {
        var organization = NewOrganization();

        Assert.Equal(0, organization.EnsureDefaultRoles(Now));
        Assert.Equal(OrganizationRoleCodes.All.Count, organization.Roles.Count);
    }

    [Fact]
    public void Status_transitions()
    {
        var organization = NewOrganization();

        organization.Suspend(Now);
        Assert.Equal(OrganizationStatus.Suspended, organization.Status);
        Assert.Equal("Organization.NotActive", Assert.Throws<DomainException>(() => organization.Suspend(Now)).Code);

        organization.Reactivate(Now);
        Assert.Equal(OrganizationStatus.Active, organization.Status);
        Assert.Equal("Organization.NotSuspended", Assert.Throws<DomainException>(() => organization.Reactivate(Now)).Code);

        organization.Close(Now);
        Assert.Equal(OrganizationStatus.Closed, organization.Status);
        Assert.Equal("Organization.AlreadyClosed", Assert.Throws<DomainException>(() => organization.Close(Now)).Code);
        Assert.Throws<DomainException>(() => organization.Reactivate(Now));
    }

    [Fact]
    public void A_non_active_organization_rejects_changes()
    {
        var organization = NewOrganization();
        organization.Suspend(Now);

        Assert.Equal("Organization.NotActive", Assert.Throws<DomainException>(() => organization.UpdateDetails(Details("Renamed"), Now)).Code);
        Assert.Equal("Organization.NotActive", Assert.Throws<DomainException>(() => organization.AddMember(Guid.NewGuid(), [Role(organization, OrganizationRoleCodes.Member)], Creator, Now)).Code);
    }

    [Fact]
    public void Update_details_changes_the_profile_and_timestamp()
    {
        var organization = NewOrganization();
        var later = Now.AddHours(1);

        organization.UpdateDetails(Details("Saigon Logistics JSC", OrganizationType.WarehouseOperator), later);

        Assert.Equal("Saigon Logistics JSC", organization.OrganizationName);
        Assert.Equal(OrganizationType.WarehouseOperator, organization.OrganizationType);
        Assert.Equal(later, organization.UpdatedAt);
        Assert.Equal(Now, organization.CreatedAt);
    }

    [Fact]
    public void Organization_type_codes_are_upper_snake_case()
    {
        Assert.Equal("SHIPPER", EnumCode.ToCode(OrganizationType.Shipper));
        Assert.Equal("TRANSPORT_COMPANY", EnumCode.ToCode(OrganizationType.TransportCompany));
        Assert.Equal("WAREHOUSE_OPERATOR", EnumCode.ToCode(OrganizationType.WarehouseOperator));
        Assert.Equal("OTHER", EnumCode.ToCode(OrganizationType.Other));
        Assert.True(EnumCode.TryParse<OrganizationType>(" transport_company ", out var parsed));
        Assert.Equal(OrganizationType.TransportCompany, parsed);
        Assert.False(EnumCode.TryParse<OrganizationType>("TransportCompany", out _));
        Assert.False(EnumCode.TryParse<OrganizationType>("2", out _));
        Assert.Throws<InvalidOperationException>(() => EnumCode.Parse<OrganizationType>("UNKNOWN"));
    }

    internal static Guid Role(Organization organization, string code) => organization.FindRole(code)!.Id;
}
