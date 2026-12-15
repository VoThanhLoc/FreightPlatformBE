using BuildingBlocks.Domain;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.Application.Verification;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>AgreementReviewDto.CanReview</c>: computed for the signed-in reviewer with the rule verify and reject enforce, the
/// same in the queue and the detail, and never a substitute for those endpoints' own checks. (The <c>PLATFORM_ADMIN</c>
/// restriction is the host's and is covered by the API tests.)
/// </summary>
public sealed class AgreementReviewEligibilityTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task Parties_of_organizations_are_refused_by_the_flag_verify_and_reject_alike_and_an_unrelated_reviewer_is_not()
    {
        var harness = new VehiclesTestHarness();
        var ownerOrganization = harness.NewOrganization();
        harness.SignIn(harness.NewMember(ownerOrganization, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(ownerOrganization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var carrier = harness.NewOrganization();
        var agreementId = await SubmittedAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "ORGANIZATION", null, carrier, Today, null, null));

        var reviewers = new (string Name, Guid User, bool Expected)[]
        {
            ("owner organization OWNER (creator)", harness.CurrentUser.UserId!.Value, false),
            ("owner organization ADMIN", harness.NewMember(ownerOrganization, OrganizationRoleCodes.Admin), false),
            ("owner organization DRIVER", harness.NewMember(ownerOrganization, OrganizationRoleCodes.Driver), false),
            ("operator organization OWNER", harness.NewMember(carrier, OrganizationRoleCodes.Owner), false),
            ("operator organization MEMBER", harness.NewMember(carrier, OrganizationRoleCodes.Member), false),
            ("unrelated", harness.NewUser(), true),
        };

        foreach (var (name, user, expected) in reviewers)
        {
            harness.SignIn(user);
            Assert.True(expected == await ReportedAsync(harness, vehicle.Id, agreementId), name);
            if (!expected)
            {
                await AssertRefusedAsync(harness, vehicle.Id, agreementId, name);
            }
        }

        // A suspended party organization does not make its members eligible.
        harness.SetOrganizationStatus(carrier, OrganizationStatusCodes.Suspended);
        var suspendedMember = reviewers.Single(r => r.Name == "operator organization OWNER").User;
        harness.SignIn(suspendedMember);
        Assert.False(await ReportedAsync(harness, vehicle.Id, agreementId));
        await AssertRefusedAsync(harness, vehicle.Id, agreementId, "suspended operator organization OWNER");
        harness.SetOrganizationStatus(carrier, OrganizationStatusCodes.Active);

        // Nothing was changed by the refusals; the eligible reviewer verifies.
        harness.SignIn(reviewers.Single(r => r.Expected).User);
        var verified = await harness.Verification().VerifyAgreementAsync(vehicle.Id, agreementId, None);
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        Assert.Equal("ACTIVE", verified.Value.Status);
    }

    [Fact]
    public async Task Individual_owner_and_operator_are_refused_and_an_eligible_reviewer_rejects()
    {
        var harness = new VehiclesTestHarness();
        var operatorUser = harness.NewUser();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreementId = await SubmittedAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "LEASE", "USER", operatorUser, null, Today, null, null));

        foreach (var user in new[] { owner, operatorUser })
        {
            harness.SignIn(user);
            Assert.False(await ReportedAsync(harness, vehicle.Id, agreementId));
            await AssertRefusedAsync(harness, vehicle.Id, agreementId, user == owner ? "owner" : "operator");
        }

        harness.SignInNewUser();
        Assert.True(await ReportedAsync(harness, vehicle.Id, agreementId));
        var rejected = await harness.Verification().RejectAgreementAsync(vehicle.Id, agreementId, "Contract missing.", None);
        Assert.True(rejected.IsSuccess, rejected.Error?.Code);
        Assert.Equal(("REJECTED", "Contract missing."), (rejected.Value.Status, rejected.Value.RejectionReason));
    }

    [Fact]
    public async Task The_creator_stays_ineligible_after_leaving_the_owner_organization()
    {
        var harness = new VehiclesTestHarness();
        var ownerOrganization = harness.NewOrganization();
        var creator = harness.SignIn(harness.NewMember(ownerOrganization, OrganizationRoleCodes.Admin));
        var vehicle = await harness.RegisterAsync(ownerOrganization);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreementId = await SubmittedAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", harness.NewUser(), null, Today, null, null));

        // No longer a member of any party: only the creator clause applies.
        Assert.True(harness.Organizations.Memberships.Remove((ownerOrganization, creator)));
        harness.SignIn(creator);

        Assert.False((await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, agreementId, None)).Value.CanReview);
        await AssertRefusedAsync(harness, vehicle.Id, agreementId, "former member creator");
    }

    [Fact]
    public async Task Eligibility_ignores_status_and_verify_and_reject_still_refuse_non_pending_agreements()
    {
        var harness = new VehiclesTestHarness();
        var operatorUser = harness.NewUser();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var draft = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, null, null), None);
        var pendingId = await SubmittedAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, null, null));

        harness.SignInNewUser();
        var verification = harness.Verification();

        // DRAFT: eligible reviewer, not in the queue, and neither verify nor reject accepts it.
        var draftDetail = (await verification.GetAgreementForReviewAsync(vehicle.Id, draft.Value.Id, None)).Value;
        Assert.Equal(("DRAFT", true), (draftDetail.Item.Status, draftDetail.CanReview));
        await AssertNotPendingAsync(verification, vehicle.Id, draft.Value.Id);

        // ACTIVE after verification: still eligible, still not reviewable again.
        Assert.True((await verification.VerifyAgreementAsync(vehicle.Id, pendingId, None)).IsSuccess);
        var activeDetail = (await verification.GetAgreementForReviewAsync(vehicle.Id, pendingId, None)).Value;
        Assert.Equal(("ACTIVE", true), (activeDetail.Item.Status, activeDetail.CanReview));
        await AssertNotPendingAsync(verification, vehicle.Id, pendingId);
        Assert.Empty((await verification.ListPendingAgreementsAsync(1, 100, None)).Value.Items);
    }

    [Fact]
    public async Task The_flag_follows_the_signed_in_reviewer_with_no_identity_taken_from_input()
    {
        var harness = new VehiclesTestHarness();
        var operatorUser = harness.NewUser();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreementId = await SubmittedAsync(harness, vehicle.Id, new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, null, null));
        var reviewer = harness.NewUser();

        // The same handler instance, the same ids: only the authenticated user differs.
        var verification = harness.Verification();
        foreach (var (user, expected) in new[] { (owner, false), (reviewer, true), (operatorUser, false), (reviewer, true) })
        {
            harness.SignIn(user);
            Assert.Equal(expected, (await verification.GetAgreementForReviewAsync(vehicle.Id, agreementId, None)).Value.CanReview);
            Assert.Equal(expected, (await verification.ListPendingAgreementsAsync(1, 100, None)).Value.Items.Single().CanReview);
        }
    }

    /// <summary>The flag as the signed-in reviewer reads it from the detail, asserting the queue entry is identical.</summary>
    private static async Task<bool> ReportedAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId)
    {
        var detail = await harness.Verification().GetAgreementForReviewAsync(vehicleId, agreementId, None);
        Assert.True(detail.IsSuccess, detail.Error?.Code);
        var queued = (await harness.Verification().ListPendingAgreementsAsync(1, 100, None)).Value.Items.Single(i => i.Item.Id == agreementId);
        Assert.Equal(queued, detail.Value);
        return detail.Value.CanReview;
    }

    private static async Task AssertRefusedAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId, string name)
    {
        var verification = harness.Verification();
        Assert.True((await verification.VerifyAgreementAsync(vehicleId, agreementId, None)).Error?.Code == "Verification.SelfVerification", $"{name}: verify");
        Assert.True((await verification.RejectAgreementAsync(vehicleId, agreementId, "Not allowed.", None)).Error?.Code == "Verification.SelfVerification", $"{name}: reject");
        Assert.Equal("PENDING_VERIFICATION", (await verification.GetAgreementForReviewAsync(vehicleId, agreementId, None)).Value.Item.Status);
    }

    private static async Task AssertNotPendingAsync(VerificationHandler verification, Guid vehicleId, Guid agreementId)
    {
        Assert.Equal("Agreement.NotPending", (await Assert.ThrowsAsync<DomainException>(() => verification.VerifyAgreementAsync(vehicleId, agreementId, None))).Code);
        Assert.Equal("Agreement.NotPending", (await Assert.ThrowsAsync<DomainException>(() => verification.RejectAgreementAsync(vehicleId, agreementId, "No.", None))).Code);
    }

    private static async Task<Guid> SubmittedAsync(VehiclesTestHarness harness, Guid vehicleId, CreateAgreementCommand command)
    {
        var created = await harness.Agreements().CreateAsync(command, None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        Assert.True((await harness.Agreements().SubmitAsync(vehicleId, created.Value.Id, None)).IsSuccess);
        return created.Value.Id;
    }
}
