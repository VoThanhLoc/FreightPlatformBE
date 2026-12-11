using Drivers.Application.Access;
using Drivers.Application.Affiliations;
using Drivers.Application.Assignments;
using Drivers.Application.Documents;
using Drivers.Application.Licenses;
using Drivers.UnitTests.Support;
using Organizations.Contracts;

namespace Drivers.UnitTests.Application;

/// <summary>Who may see and change what: self, organization roles, isolation between organizations, platform operators.</summary>
public sealed class AuthorizationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(OrganizationRoleCodes.Owner, true, true, true)]
    [InlineData(OrganizationRoleCodes.Admin, true, true, true)]
    [InlineData(OrganizationRoleCodes.Manager, true, false, true)]
    [InlineData(OrganizationRoleCodes.Dispatcher, true, false, true)]
    [InlineData(OrganizationRoleCodes.Accountant, true, false, false)]
    [InlineData(OrganizationRoleCodes.Driver, false, false, false)]
    [InlineData(OrganizationRoleCodes.Member, false, false, false)]
    public void Role_matrix(string role, bool readDrivers, bool manageAffiliations, bool manageAssignments)
    {
        var permissions = DriverRolePolicy.PermissionsOf([role]);
        Assert.Equal(readDrivers, permissions.Contains(DriverPermissions.DriverRead));
        Assert.Equal(manageAffiliations, permissions.Contains(DriverPermissions.AffiliationManage));
        Assert.Equal(manageAssignments, permissions.Contains(DriverPermissions.AssignmentManage));
    }

    [Fact]
    public void Every_organization_role_is_in_the_matrix()
    {
        Assert.All(OrganizationRoleCodes.All, role => Assert.True(DriverRolePolicy.Matrix.ContainsKey(role)));
        Assert.Empty(DriverRolePolicy.PermissionsOf(["PLATFORM_ADMIN"]));
    }

    [Fact]
    public async Task Unrelated_user_gets_404_for_a_driver_and_its_data()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync();
        h.SignInNewUser();

        Assert.Equal("Driver.NotFound", (await h.Profiles().GetAsync(driver.Id, None)).Error?.Code);
        Assert.Equal("Driver.NotFound", (await h.Licenses().ListAsync(driver.Id, null, null, null, None)).Error?.Code);
        Assert.Equal("Driver.NotFound", (await h.Documents().ListAsync(driver.Id, null, null, null, null, None)).Error?.Code);
        Assert.Equal("Driver.NotFound", (await h.Eligibility().CheckAsync(driver.Id, null, null, None)).Error?.Code);
        Assert.Empty((await h.Profiles().ListAsync(null, null, null, null, None)).Value.Items);
    }

    [Fact]
    public async Task Membership_alone_does_not_reveal_a_driver_only_an_open_affiliation_does()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        h.Organizations.Memberships[(org, driver.UserId)] = [OrganizationRoleCodes.Driver];
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));

        Assert.Equal("Driver.NotFound", (await h.Profiles().GetAsync(driver.Id, None)).Error?.Code);

        await h.AffiliateAsync(driver, org);
        var seen = await h.Profiles().GetAsync(driver.Id, None);
        Assert.True(seen.IsSuccess);
        Assert.Equal("ORGANIZATION", seen.Value.Relation);
        Assert.Null(seen.Value.StatusReason);
    }

    [Fact]
    public async Task Another_organization_cannot_reach_an_affiliated_driver_or_its_affiliations()
    {
        var h = new DriversTestHarness();
        var orgA = h.NewOrganization();
        var orgB = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        var affiliationId = await h.AffiliateAsync(driver, orgA);
        var ownerB = h.SignIn(h.NewMember(orgB, OrganizationRoleCodes.Owner));

        Assert.Equal("Driver.NotFound", (await h.Profiles().GetAsync(driver.Id, None)).Error?.Code);
        Assert.Equal("Affiliation.NotFound", (await h.Affiliations().GetForOrganizationAsync(orgB, affiliationId, None)).Error?.Code);
        Assert.Equal("Affiliation.NotFound", (await h.Affiliations().TerminateAsync(orgB, affiliationId, "x", None)).Error?.Code);
        Assert.Equal("Organization.NotFound", (await h.Affiliations().ListForOrganizationAsync(orgA, null, null, null, None)).Error?.Code);
        Assert.Equal("Organization.NotFound", (await h.Profiles().ListAsync(orgA, null, null, null, None)).Error?.Code);
        Assert.Empty((await h.Profiles().ListAsync(orgB, null, null, null, None)).Value.Items);
        Assert.NotEqual(Guid.Empty, ownerB);
    }

    [Fact]
    public async Task Organization_sees_licence_numbers_masked_the_driver_sees_them_in_full()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, org);
        var full = driver.Licenses.Single().LicenseNumber;

        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Dispatcher));
        var masked = (await h.Licenses().ListAsync(driver.Id, null, null, null, None)).Value.Items.Single().LicenseNumber;
        Assert.DoesNotContain(full, masked, StringComparison.Ordinal);
        Assert.EndsWith(full[^4..], masked, StringComparison.Ordinal);

        h.SignIn(driver.UserId);
        Assert.Equal(full, (await h.Licenses().ListAsync(driver.Id, null, null, null, None)).Value.Items.Single().LicenseNumber);
    }

    [Fact]
    public async Task Accountant_cannot_read_licences_or_documents()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, org);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Accountant));

        Assert.True((await h.Profiles().GetAsync(driver.Id, None)).IsSuccess);
        Assert.Equal("Driver.Forbidden", (await h.Licenses().ListAsync(driver.Id, null, null, null, None)).Error?.Code);
        Assert.Equal("Driver.Forbidden", (await h.Documents().ListAsync(driver.Id, null, null, null, null, None)).Error?.Code);
    }

    [Fact]
    public async Task Organization_cannot_record_licences_or_documents_for_a_driver()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        await h.AffiliateAsync(driver, org);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));

        var license = await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(4), null, null), None);
        var document = await h.Documents().RegisterAsync(new RegisterDriverDocumentCommand(driver.Id, "DRIVING_LICENSE", "gplx.pdf", "application/pdf", 1000, null, null), None);
        Assert.Equal("Driver.SelfOnly", license.Error?.Code);
        Assert.Equal("Driver.SelfOnly", document.Error?.Code);
    }

    [Fact]
    public async Task Organization_sees_only_licence_and_health_documents()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        await h.AffiliateAsync(driver, org);
        h.SignIn(driver.UserId);
        var licenseDoc = await h.Documents().RegisterAsync(new RegisterDriverDocumentCommand(driver.Id, "DRIVING_LICENSE", "gplx.pdf", "application/pdf", 1000, null, null), None);
        var idCard = await h.Documents().RegisterAsync(new RegisterDriverDocumentCommand(driver.Id, "IDENTITY_CARD", "cccd.pdf", "application/pdf", 1000, null, null), None);
        Assert.Equal("PENDING_UPLOAD", licenseDoc.Value.Status);
        Assert.Equal(2, (await h.Documents().ListAsync(driver.Id, null, null, null, null, None)).Value.TotalCount);

        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Manager));
        var listed = (await h.Documents().ListAsync(driver.Id, null, null, null, null, None)).Value.Items;
        Assert.Equal([licenseDoc.Value.Id], listed.Select(d => d.Id));
        Assert.Equal("Document.NotFound", (await h.Documents().GetAsync(driver.Id, idCard.Value.Id, None)).Error?.Code);
        Assert.Empty((await h.Documents().ListAsync(driver.Id, "IDENTITY_CARD", null, null, null, None)).Value.Items);
    }

    [Fact]
    public async Task Admin_cannot_affiliate_a_user_who_did_not_join_as_driver()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Admin));

        // Not a member at all, then a member without the DRIVER role, then a DRIVER member without a driver profile.
        var notMember = await h.Affiliations().CreateAsync(new CreateAffiliationCommand(org, driver.UserId, "EMPLOYEE", null), None);
        h.Organizations.Memberships[(org, driver.UserId)] = [OrganizationRoleCodes.Member];
        var wrongRole = await h.Affiliations().CreateAsync(new CreateAffiliationCommand(org, driver.UserId, "EMPLOYEE", null), None);
        var noProfile = await h.Affiliations().CreateAsync(new CreateAffiliationCommand(org, h.NewMember(org, OrganizationRoleCodes.Driver), "EMPLOYEE", null), None);

        Assert.All([notMember, wrongRole, noProfile], r => Assert.Equal("Affiliation.RequiresDriverMember", r.Error?.Code));
        Assert.Empty(driver.Affiliations);
    }

    [Theory]
    [InlineData(OrganizationRoleCodes.Manager)]
    [InlineData(OrganizationRoleCodes.Dispatcher)]
    [InlineData(OrganizationRoleCodes.Driver)]
    public async Task Only_owner_and_admin_manage_affiliations(string role)
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        h.Organizations.Memberships[(org, driver.UserId)] = [OrganizationRoleCodes.Driver];
        h.SignIn(h.NewMember(org, role));

        var result = await h.Affiliations().CreateAsync(new CreateAffiliationCommand(org, driver.UserId, "EMPLOYEE", null), None);
        Assert.Equal("Organization.Forbidden", result.Error?.Code);
    }

    [Fact]
    public async Task Suspended_organization_cannot_change_affiliations()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        var affiliationId = await h.AffiliateAsync(driver, org);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));
        h.SetOrganizationStatus(org, OrganizationStatusCodes.Suspended);

        Assert.Equal("Organization.NotActive", (await h.Affiliations().SuspendAsync(org, affiliationId, "Paperwork", None)).Error?.Code);
        Assert.True((await h.Affiliations().GetForOrganizationAsync(org, affiliationId, None)).IsSuccess);
    }

    [Fact]
    public async Task Driver_cannot_promote_themself_into_a_reviewer_and_affiliated_members_cannot_review()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewDriverAsync();
        await h.AffiliateAsync(driver, org);
        h.SignIn(driver.UserId);
        var license = await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(4), null, null), None);
        await h.Licenses().SubmitAsync(driver.Id, license.Value.Id, None);

        Assert.Equal("Verification.ConflictOfInterest", (await h.Verification().VerifyLicenseAsync(driver.Id, license.Value.Id, None)).Error?.Code);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));
        Assert.Equal("Verification.ConflictOfInterest", (await h.Verification().VerifyLicenseAsync(driver.Id, license.Value.Id, None)).Error?.Code);
        Assert.Equal("PENDING_VERIFICATION", (await h.Licenses().GetAsync(driver.Id, license.Value.Id, None)).Value.Status);
    }

    [Fact]
    public async Task Assigning_as_an_organization_the_caller_does_not_belong_to_is_404()
    {
        var h = new DriversTestHarness();
        var orgA = h.NewOrganization();
        var orgB = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, orgA);
        var vehicle = h.NewVehicle(DriversTestHarness.OrganizationParty(orgA));
        h.SignIn(h.NewMember(orgB, OrganizationRoleCodes.Owner));

        var result = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, vehicle, "ORGANIZATION", orgA, "PRIMARY", null, null), None);
        Assert.Equal("Organization.NotFound", result.Error?.Code);
        Assert.Empty(h.Store.Assignments);
    }

    [Fact]
    public async Task Organization_cannot_assign_a_driver_to_a_vehicle_it_neither_owns_nor_operates()
    {
        var h = new DriversTestHarness();
        var orgA = h.NewOrganization();
        var orgB = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, orgA);
        var vehicleOfB = h.NewVehicle(DriversTestHarness.OrganizationParty(orgB));
        h.SignIn(h.NewMember(orgA, OrganizationRoleCodes.Dispatcher));

        var result = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, vehicleOfB, "ORGANIZATION", orgA, "PRIMARY", null, null), None);
        Assert.Equal("Vehicle.NotFound", result.Error?.Code);
    }

    [Fact]
    public async Task Organization_cannot_assign_a_driver_who_is_not_affiliated_with_it()
    {
        var h = new DriversTestHarness();
        var orgA = h.NewOrganization();
        var orgB = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, orgB);
        var vehicle = h.NewVehicle(DriversTestHarness.OrganizationParty(orgA));
        h.SignIn(h.NewMember(orgA, OrganizationRoleCodes.Owner));

        var result = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, vehicle, "ORGANIZATION", orgA, "PRIMARY", null, null), None);
        Assert.Equal("Driver.NotFound", result.Error?.Code);
    }

    [Fact]
    public async Task Individual_owner_can_assign_only_themself()
    {
        var h = new DriversTestHarness();
        var me = await h.NewVerifiedDriverAsync();
        var someoneElse = await h.NewVerifiedDriverAsync();
        var vehicle = h.NewVehicle(DriversTestHarness.UserParty(me.UserId));
        h.SignIn(me.UserId);

        var other = await h.Assignments().CreateAsync(new CreateAssignmentCommand(someoneElse.Id, vehicle, "USER", null, "PRIMARY", null, null), None);
        var self = await h.Assignments().CreateAsync(new CreateAssignmentCommand(me.Id, vehicle, "USER", null, "PRIMARY", null, null), None);
        Assert.Equal("Driver.NotFound", other.Error?.Code);
        Assert.True(self.IsSuccess, self.Error?.Code);
    }

    [Fact]
    public async Task Unrelated_user_cannot_see_or_end_an_assignment()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, org);
        var vehicle = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Dispatcher));
        var assignment = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, vehicle, "ORGANIZATION", org, "PRIMARY", null, null), None);

        h.SignInNewUser();
        Assert.Equal("Assignment.NotFound", (await h.Assignments().GetAsync(assignment.Value.Id, None)).Error?.Code);
        Assert.Equal("Assignment.NotFound", (await h.Assignments().EndAsync(assignment.Value.Id, "x", None)).Error?.Code);

        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Accountant));
        Assert.True((await h.Assignments().GetAsync(assignment.Value.Id, None)).IsSuccess);
        Assert.Equal("Driver.Forbidden", (await h.Assignments().EndAsync(assignment.Value.Id, "x", None)).Error?.Code);
    }
}
