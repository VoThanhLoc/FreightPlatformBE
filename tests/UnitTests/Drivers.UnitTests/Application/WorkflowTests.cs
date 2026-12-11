using BuildingBlocks.Domain;
using Drivers.Application.Abstractions;
using Drivers.Application.Affiliations;
using Drivers.Application.Assignments;
using Drivers.Application.Documents;
using Drivers.Application.Licenses;
using Drivers.Application.Profiles;
using Drivers.Contracts;
using Drivers.Domain.Assignments;
using Drivers.Domain.Audit;
using Drivers.Domain.Common;
using Drivers.Domain.Eligibility;
using Drivers.Domain.Reminders;
using Drivers.UnitTests.Support;
using Organizations.Contracts;

namespace Drivers.UnitTests.Application;

/// <summary>End-to-end use cases over in-memory persistence.</summary>
public sealed class WorkflowTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task A_user_has_at_most_one_driver_profile_and_needs_an_active_account()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        h.SignIn(driver.UserId);
        Assert.Equal("Driver.AlreadyRegistered", (await h.Profiles().RegisterMeAsync(new DriverProfileCommand(null, null), None)).Error?.Code);

        h.SignIn(h.NewUser(active: false));
        Assert.Equal("Driver.AccountNotActive", (await h.Profiles().RegisterMeAsync(new DriverProfileCommand(null, null), None)).Error?.Code);
        Assert.Equal("Driver.ProfileNotFound", (await h.Profiles().GetMeAsync(None)).Error?.Code);
    }

    [Fact]
    public async Task Concurrent_profile_creation_is_reported_as_already_registered()
    {
        var h = new DriversTestHarness();
        h.SignInNewUser();
        h.Store.PlanSaveOutcome(SaveOutcome.UniqueConstraintViolation);
        Assert.Equal("Driver.AlreadyRegistered", (await h.Profiles().RegisterMeAsync(new DriverProfileCommand(null, null), None)).Error?.Code);
    }

    [Fact]
    public async Task Driver_records_submits_and_platform_verifies_a_licence_scheduling_a_reminder()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync("CE");

        var license = driver.Licenses.Single();
        Assert.True(license.IsVerified);
        var reminder = Assert.Single(h.Store.Reminders);
        Assert.Equal(license.Id, reminder.LicenseId);
        Assert.Equal(license.ExpiresAt!.Value - LicenseExpiryReminder.LeadTime, reminder.DueAt);
        Assert.Contains(h.Store.AuditEntries, e => e.Action == DriverAuditAction.LicenseVerified);
    }

    [Fact]
    public async Task Verified_renewal_suppresses_the_old_reminder_and_schedules_a_new_one()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync("C");
        var old = driver.Licenses.Single();
        h.SignIn(driver.UserId);
        var renewal = await h.Licenses().AddAsync(
            new AddLicenseCommand(driver.Id, "C", old.LicenseNumber, DriverBuilder.Today, DriverBuilder.Today.AddYears(10), null, null), None);
        Assert.True(renewal.IsSuccess, renewal.Error?.Code);
        await h.Licenses().SubmitAsync(driver.Id, renewal.Value.Id, None);
        h.SignInNewUser();
        Assert.True((await h.Verification().VerifyLicenseAsync(driver.Id, renewal.Value.Id, None)).IsSuccess);

        Assert.Equal(ReminderStatus.Suppressed, h.Store.Reminders.Single(r => r.LicenseId == old.Id).Status);
        Assert.Equal(ReminderStatus.Pending, h.Store.Reminders.Single(r => r.LicenseId == renewal.Value.Id).Status);

        // Rescheduling again is idempotent.
        Assert.True((await h.Verification().ListPendingLicensesAsync(null, null, None)).IsSuccess);
        Assert.Equal(2, h.Store.Reminders.Count);
    }

    [Fact]
    public async Task Licence_validation_errors_are_reported()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        h.SignIn(driver.UserId);

        Assert.Equal("License.ClassUnknown", (await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "Z9", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, null), None)).Error?.Code);
        Assert.Equal("License.NumberInvalid", (await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "ABC", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, null), None)).Error?.Code);
        Assert.Equal("Document.NotUsable", (await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, Guid.CreateVersion7()), None)).Error?.Code);

        var idCard = await h.Documents().RegisterAsync(new RegisterDriverDocumentCommand(driver.Id, "IDENTITY_CARD", "cccd.pdf", "application/pdf", 100, null, null), None);
        Assert.Equal("Document.NotUsable", (await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, idCard.Value.Id), None)).Error?.Code);
        var gplx = await h.Documents().RegisterAsync(new RegisterDriverDocumentCommand(driver.Id, "DRIVING_LICENSE", "gplx.pdf", "application/pdf", 100, null, null), None);
        Assert.True((await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "C", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, gplx.Value.Id), None)).IsSuccess);
    }

    [Fact]
    public async Task Organization_assigns_an_eligible_driver_and_conflicts_are_rejected()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync("C");
        var coDriver = await h.NewVerifiedDriverAsync("C");
        await h.AffiliateAsync(driver, org);
        await h.AffiliateAsync(coDriver, org);
        var truck = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        var secondTruck = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Dispatcher));

        var primary = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, truck, "ORGANIZATION", org, "PRIMARY", null, null), None);
        Assert.True(primary.IsSuccess, primary.Error?.Code);
        Assert.Equal("ACTIVE", primary.Value.Status);

        var secondPrimary = await Assert.ThrowsAsync<DomainException>(() => h.Assignments().CreateAsync(new CreateAssignmentCommand(coDriver.Id, truck, "ORGANIZATION", org, "PRIMARY", null, null), None));
        Assert.Equal("Assignment.VehicleHasPrimaryDriver", secondPrimary.Code);
        Assert.True((await h.Assignments().CreateAsync(new CreateAssignmentCommand(coDriver.Id, truck, "ORGANIZATION", org, "CO_DRIVER", null, null), None)).IsSuccess);

        var doubleBooked = await Assert.ThrowsAsync<DomainException>(() => h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, secondTruck, "ORGANIZATION", org, "PRIMARY", null, null), None));
        Assert.Equal("Assignment.DriverAlreadyAssigned", doubleBooked.Code);
        Assert.Equal(2, h.Store.Locks.Count(l => l.Scope == ConcurrencyLockScope.Driver));
        Assert.Single(h.Store.Locks, l => l.Scope == ConcurrencyLockScope.Vehicle && l.ScopeId == truck);
    }

    [Fact]
    public async Task Driver_without_a_covering_licence_cannot_be_assigned()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync("B");
        await h.AffiliateAsync(driver, org);
        var heavyTruck = h.NewVehicle(DriversTestHarness.OrganizationParty(org), grossWeight: 15_000m);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Manager));

        var result = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, heavyTruck, "ORGANIZATION", org, "PRIMARY", null, null), None);
        Assert.Equal("Assignment.DriverNotEligible", result.Error?.Code);
        Assert.Contains(DriverEligibilityReasonCodes.LicenseClassInsufficient, result.Error!.Message, StringComparison.Ordinal);
        Assert.Empty(h.Store.Assignments);
    }

    [Fact]
    public async Task Operator_under_an_agreement_may_assign_and_an_inactive_vehicle_cannot_be_assigned()
    {
        var h = new DriversTestHarness();
        var operatorOrg = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync("C");
        await h.AffiliateAsync(driver, operatorOrg);
        var leased = h.NewVehicle(DriversTestHarness.UserParty(Guid.CreateVersion7()), operators: [DriversTestHarness.OrganizationParty(operatorOrg)]);
        var parked = h.NewVehicle(DriversTestHarness.OrganizationParty(operatorOrg), status: "INACTIVE");
        h.SignIn(h.NewMember(operatorOrg, OrganizationRoleCodes.Owner));

        Assert.Equal("Assignment.VehicleNotActive", (await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, parked, "ORGANIZATION", operatorOrg, "PRIMARY", null, null), None)).Error?.Code);
        Assert.True((await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, leased, "ORGANIZATION", operatorOrg, "PRIMARY", null, null), None)).IsSuccess);
    }

    [Fact]
    public async Task Concurrent_assignment_commit_is_a_409()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, org);
        var truck = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));
        h.Store.PlanSaveOutcome(SaveOutcome.ConcurrencyConflict);

        var result = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, truck, "ORGANIZATION", org, "PRIMARY", null, null), None);
        Assert.Equal("Driver.ConcurrentModification", result.Error?.Code);
    }

    [Fact]
    public async Task Terminating_an_affiliation_ends_that_organizations_assignments_and_keeps_history()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        var affiliationId = await h.AffiliateAsync(driver, org);
        var truck = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        var owner = h.SignIn(h.NewMember(org, OrganizationRoleCodes.Owner));
        var assignment = await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, truck, "ORGANIZATION", org, "PRIMARY", null, null), None);

        var terminated = await h.Affiliations().TerminateAsync(org, affiliationId, "Contract ended", None);
        Assert.Equal("TERMINATED", terminated.Value.Status);
        Assert.Equal(AssignmentStatus.Ended, h.Store.Assignments.Single().Status);

        // History stays visible to the organization; the driver itself no longer is.
        Assert.Single((await h.Affiliations().ListForOrganizationAsync(org, null, null, null, None)).Value.Items);
        Assert.Equal("ENDED", (await h.Assignments().GetAsync(assignment.Value.Id, None)).Value.Status);
        Assert.Equal("Driver.NotFound", (await h.Profiles().GetAsync(driver.Id, None)).Error?.Code);
        Assert.NotEqual(Guid.Empty, owner);

        // Affiliating again creates a new record.
        await h.AffiliateAsync(driver, org);
        Assert.Equal(2, driver.Affiliations.Count);
    }

    [Fact]
    public async Task Driver_resigns_and_deactivation_ends_assignments()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        var affiliationId = await h.AffiliateAsync(driver, org);
        var truck = h.NewVehicle(DriversTestHarness.UserParty(driver.UserId));
        h.SignIn(driver.UserId);
        Assert.True((await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, truck, "USER", null, "PRIMARY", null, null), None)).IsSuccess);

        Assert.Equal("TERMINATED", (await h.Affiliations().ResignAsync(affiliationId, "Moving on", None)).Value.Status);
        Assert.Equal(AssignmentStatus.Active, h.Store.Assignments.Single().Status);

        Assert.Equal("INACTIVE", (await h.Profiles().DeactivateMeAsync(None)).Value.Status);
        Assert.Equal(AssignmentStatus.Ended, h.Store.Assignments.Single().Status);
        Assert.Single((await h.Affiliations().ListMineAsync(None)).Value);
    }

    [Fact]
    public async Task Platform_suspension_ends_assignments_and_blocks_eligibility()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync();
        var truck = h.NewVehicle(DriversTestHarness.UserParty(driver.UserId));
        h.SignIn(driver.UserId);
        await h.Assignments().CreateAsync(new CreateAssignmentCommand(driver.Id, truck, "USER", null, "PRIMARY", null, null), None);

        h.SignInNewUser();
        Assert.Equal("SUSPENDED", (await h.Verification().SuspendDriverAsync(driver.Id, "Licence under investigation", None)).Value.Status);
        Assert.Equal(AssignmentStatus.Ended, h.Store.Assignments.Single().Status);

        h.SignIn(driver.UserId);
        var eligibility = await h.Eligibility().CheckAsync(driver.Id, null, truck, None);
        Assert.Equal(DriverEligibilityOutcomes.Ineligible, eligibility.Value.Outcome);
        Assert.Contains(eligibility.Value.Reasons, r => r.Code == DriverEligibilityReasonCodes.DriverNotActive);
    }

    [Fact]
    public async Task Eligibility_check_reports_reason_codes_for_an_organization_and_vehicle()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync("C");
        await h.AffiliateAsync(driver, org);
        var truck = h.NewVehicle(DriversTestHarness.OrganizationParty(org));
        var tractor = h.NewVehicle(DriversTestHarness.OrganizationParty(org), type: "TRACTOR");
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Dispatcher));

        Assert.Equal(DriverEligibilityOutcomes.Eligible, (await h.Eligibility().CheckAsync(driver.Id, org, truck, None)).Value.Outcome);

        var forTractor = (await h.Eligibility().CheckAsync(driver.Id, org, tractor, None)).Value;
        Assert.Equal(DriverEligibilityOutcomes.Ineligible, forTractor.Outcome);

        // The driver leaves the organization's DRIVER role.
        h.Organizations.Memberships[(org, driver.UserId)] = [OrganizationRoleCodes.Member];
        var noRole = (await h.Eligibility().CheckAsync(driver.Id, org, truck, None)).Value;
        Assert.Contains(noRole.Reasons, r => r.Code == DriverEligibilityReasonCodes.DriverMembershipInactive);
    }

    [Fact]
    public async Task Eligibility_check_does_not_reveal_foreign_vehicles_or_organizations()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var otherOrg = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync();
        await h.AffiliateAsync(driver, org);
        var foreignVehicle = h.NewVehicle(DriversTestHarness.OrganizationParty(otherOrg));
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Dispatcher));

        Assert.Equal("Vehicle.NotFound", (await h.Eligibility().CheckAsync(driver.Id, null, foreignVehicle, None)).Error?.Code);
        Assert.Equal("Organization.NotFound", (await h.Eligibility().CheckAsync(driver.Id, otherOrg, null, None)).Error?.Code);
    }

    [Fact]
    public async Task Public_eligibility_service_evaluates_without_caller_scope()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        var service = new Drivers.Application.Eligibility.DriverEligibilityService(
            h.Store, h.Vehicles, new Drivers.Application.Eligibility.DriverEligibilityEvaluator(h.Users, h.Organizations, h.Store), h.Clock);

        var result = await service.CheckAsync(driver.Id, new DriverRequirements(), None);
        Assert.Equal(DriverEligibilityOutcomes.Ineligible, result!.Outcome);
        Assert.Contains(result.Reasons, r => r.Code == DriverEligibilityReasonCodes.NoVerifiedLicense);
        Assert.Null(await service.CheckAsync(Guid.CreateVersion7(), new DriverRequirements(), None));
    }

    [Fact]
    public async Task Public_eligibility_service_reports_an_unknown_vehicle_as_an_explicit_blocking_reason()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync("C");
        var service = new Drivers.Application.Eligibility.DriverEligibilityService(
            h.Store, h.Vehicles, new Drivers.Application.Eligibility.DriverEligibilityEvaluator(h.Users, h.Organizations, h.Store), h.Clock);

        var result = await service.CheckAsync(driver.Id, new DriverRequirements(VehicleId: Guid.CreateVersion7()), None);

        Assert.NotNull(result);
        Assert.Equal(DriverEligibilityOutcomes.Ineligible, result.Outcome);
        var reason = Assert.Single(result.Reasons);
        Assert.Equal(DriverEligibilityReasonCodes.VehicleNotFound, reason.Code);
        Assert.Equal("BLOCKING", reason.Severity);
    }

    [Fact]
    public async Task Ending_assignments_touches_the_driver_lock_even_when_none_is_active()
    {
        var h = new DriversTestHarness();
        var org = h.NewOrganization();
        var driver = await h.NewVerifiedDriverAsync("C");
        var affiliation = await h.AffiliateAsync(driver, org);
        Assert.DoesNotContain(h.Store.Locks, l => l.Scope == ConcurrencyLockScope.Driver);
        h.SignIn(h.NewMember(org, OrganizationRoleCodes.Admin));

        Assert.True((await h.Affiliations().TerminateAsync(org, affiliation, "Contract ended.", None)).IsSuccess);

        Assert.Single(h.Store.Locks, l => l.Scope == ConcurrencyLockScope.Driver && l.ScopeId == driver.Id);
    }

    [Fact]
    public async Task Audit_entries_never_contain_the_licence_number()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewVerifiedDriverAsync();
        var number = driver.Licenses.Single().LicenseNumber;
        Assert.NotEmpty(h.Store.AuditEntries);
        Assert.All(h.Store.AuditEntries, e => Assert.DoesNotContain(number, e.Details ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pending_licence_queue_lists_submissions()
    {
        var h = new DriversTestHarness();
        var driver = await h.NewDriverAsync();
        h.SignIn(driver.UserId);
        var license = await h.Licenses().AddAsync(new AddLicenseCommand(driver.Id, "D", "790123456789", DriverBuilder.Today.AddYears(-1), DriverBuilder.Today.AddYears(2), null, null), None);
        await h.Licenses().SubmitAsync(driver.Id, license.Value.Id, None);

        h.SignInNewUser();
        var queue = (await h.Verification().ListPendingLicensesAsync(null, null, None)).Value;
        Assert.Equal(license.Value.Id, Assert.Single(queue.Items).License.Id);
        Assert.Equal("REJECTED", (await h.Verification().RejectLicenseAsync(driver.Id, license.Value.Id, "Photo unreadable", None)).Value.Status);
        Assert.Empty((await h.Verification().ListPendingLicensesAsync(null, null, None)).Value.Items);
    }
}
