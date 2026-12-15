using Vehicles.Application.Agreements;
using Vehicles.Domain.Vehicles;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>VerificationHandler.GetAgreementForReviewAsync</c>: one agreement for a platform reviewer, in the queue entry's
/// shape and any status, with the same not-found rules as verify and reject. (The <c>PLATFORM_ADMIN</c> restriction is the
/// host's and is covered by the API tests.)
/// </summary>
public sealed class AgreementReviewDetailTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task An_unrelated_reviewer_reads_the_agreement_like_its_queue_entry_in_any_status_without_writing()
    {
        var (harness, vehicle, agreementId, operatorUser) = await PendingAgreementAsync();
        var auditEntries = harness.Store.AuditEntries.Count;

        var reviewer = harness.SignInNewUser();
        var queued = (await harness.Verification().ListPendingAgreementsAsync(1, 100, None)).Value.Items.Single(i => i.Item.Id == agreementId);
        var detail = await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, agreementId, None);

        Assert.True(detail.IsSuccess, detail.Error?.Code);
        Assert.Equal(queued, detail.Value);
        Assert.Equal((vehicle.Id, vehicle.VehicleCode, vehicle.LicensePlate), (detail.Value.VehicleId, detail.Value.VehicleCode, detail.Value.LicensePlate));
        Assert.Equal(("PENDING_VERIFICATION", operatorUser, false), (detail.Value.Item.Status, detail.Value.Item.OperatorUserId, detail.Value.Item.CanTerminate));
        Assert.Equal(auditEntries, harness.Store.AuditEntries.Count);

        // The portal read stays refused to the same reviewer: it has no relation to the vehicle.
        Assert.Equal("Vehicle.NotFound", (await harness.Agreements().GetAsync(vehicle.Id, agreementId, None)).Error!.Code);

        // After the review the detail reports the outcome, which the queue no longer lists.
        harness.SignInNewUser();
        Assert.True((await harness.Verification().VerifyAgreementAsync(vehicle.Id, agreementId, None)).IsSuccess);
        harness.SignIn(reviewer);
        var verified = await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, agreementId, None);
        Assert.Equal("ACTIVE", verified.Value.Item.Status);
        Assert.NotNull(verified.Value.Item.VerifiedByUserId);
        Assert.DoesNotContain((await harness.Verification().ListPendingAgreementsAsync(1, 100, None)).Value.Items, i => i.Item.Id == agreementId);
    }

    [Fact]
    public async Task Unknown_or_mismatched_ids_are_not_found_like_verify_and_reject()
    {
        var (harness, vehicle, agreementId, _) = await PendingAgreementAsync();
        harness.SignInNewUser();
        var otherVehicle = await harness.RegisterAsync(plate: "51C-999.99");
        var verification = harness.Verification();

        Assert.Equal("Vehicle.NotFound", (await verification.GetAgreementForReviewAsync(Guid.CreateVersion7(), agreementId, None)).Error!.Code);
        Assert.Equal("Agreement.NotFound", (await verification.GetAgreementForReviewAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error!.Code);
        Assert.Equal("Agreement.NotFound", (await verification.GetAgreementForReviewAsync(otherVehicle.Id, agreementId, None)).Error!.Code);

        // Verify and reject answer the mismatch the same way.
        Assert.Equal("Agreement.NotFound", (await verification.VerifyAgreementAsync(otherVehicle.Id, agreementId, None)).Error!.Code);
        Assert.Equal("Agreement.NotFound", (await verification.RejectAgreementAsync(otherVehicle.Id, agreementId, "No.", None)).Error!.Code);
    }

    [Fact]
    public async Task A_reviewer_who_is_a_party_may_read_it_but_still_may_not_verify_it()
    {
        var (harness, vehicle, agreementId, operatorUser) = await PendingAgreementAsync();
        harness.SignIn(operatorUser);

        var detail = await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, agreementId, None);
        Assert.Equal("PENDING_VERIFICATION", detail.Value.Item.Status);
        Assert.True(detail.Value.Item.CanTerminate);
        Assert.Equal("Verification.SelfVerification", (await harness.Verification().VerifyAgreementAsync(vehicle.Id, agreementId, None)).Error!.Code);
    }

    /// <summary>A verified vehicle owned by a user, with a submitted service contract to another user.</summary>
    private static async Task<(VehiclesTestHarness Harness, Vehicle Vehicle, Guid AgreementId, Guid OperatorUser)> PendingAgreementAsync()
    {
        var harness = new VehiclesTestHarness();
        var operatorUser = harness.NewUser();
        harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);

        var created = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", "USER", operatorUser, null, Today, null, null), None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, created.Value.Id, None)).IsSuccess);
        return (harness, vehicle, created.Value.Id, operatorUser);
    }
}
