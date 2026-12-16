using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Application.Results;
using BuildingBlocks.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Vehicles.Application.Access;
using Vehicles.Application.Common;
using Vehicles.Application.Verification;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// <c>VerificationHandler.GetAgreementVerificationEligibilityAsync</c>: the domain's verification blockers for one
/// agreement, evaluated at one read of the clock, with the review detail's not-found rules, never depending on the caller
/// and never changing, auditing or saving anything. (The <c>PLATFORM_ADMIN</c> restriction is the host's.)
/// </summary>
public sealed class AgreementVerificationEligibilityTests
{
    private const string OwnerChangedMessage = "The vehicle's verified owner is no longer the party that granted this agreement.";
    private const string AlreadyEndedMessage = "The agreement's end date has passed.";
    private const string ConflictMessage = "An active agreement already grants incompatible operating rights for an overlapping period.";

    private static readonly CancellationToken None = CancellationToken.None;

    /// <summary>Ten days after <see cref="Now"/>.</summary>
    private static readonly DateTimeOffset Later = Now.AddDays(10);

    [Fact]
    public async Task A_verifiable_agreement_has_no_blockers_and_verify_then_succeeds()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var agreement = Pending(vehicle, AgreementType.Lease, Today);
        harness.SignInNewUser();

        var result = await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.True(result.Value.CanVerify);
        Assert.Empty(result.Value.Blockers);
        Assert.Equal(harness.Clock.UtcNow, result.Value.EvaluatedAt);
        Assert.True((await harness.Verification().VerifyAgreementAsync(vehicle.Id, agreement.Id, None)).IsSuccess);
    }

    [Fact]
    public async Task One_blocker_is_reported_with_its_code_and_message_and_is_what_verify_fails_with()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var agreement = Pending(vehicle, AgreementType.Lease, Today);
        TransferOwnership(vehicle);
        harness.SignInNewUser();

        var result = await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None);

        Assert.False(result.Value.CanVerify);
        Assert.Equal([new AgreementVerificationBlockerDto("Agreement.OwnerChanged", OwnerChangedMessage)], result.Value.Blockers);
        await AssertVerifyFailsWithAsync(harness, vehicle.Id, agreement.Id, result.Value.Blockers[0]);
    }

    [Fact]
    public async Task An_agreement_not_pending_verification_is_blocked_as_not_pending()
    {
        var (harness, vehicle, owner) = await OwnedVehicleAsync();
        var draft = vehicle.CreateOperatingAgreement(PartyReference.User(harness.NewUser()), AgreementType.Lease, Today, null, null, owner, Now);
        harness.SignInNewUser();

        var result = await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, draft.Id, None);

        Assert.Equal(
            [new AgreementVerificationBlockerDto("Agreement.NotPending", "Only an agreement pending verification can be verified or rejected.")],
            result.Value.Blockers);
        await AssertVerifyFailsWithAsync(harness, vehicle.Id, draft.Id, result.Value.Blockers[0]);
    }

    [Fact]
    public async Task Several_blockers_keep_the_domain_order_codes_and_messages()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var active = Pending(vehicle, AgreementType.Lease, Today);
        var pending = Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(5));
        vehicle.VerifyOperatingAgreement(active.Id, PlatformOperator, Now);
        TransferOwnership(vehicle);
        harness.Clock.UtcNow = Later;
        harness.SignInNewUser();

        var result = await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, pending.Id, None);

        Assert.False(result.Value.CanVerify);
        Assert.Equal(
            [
                new AgreementVerificationBlockerDto("Agreement.OwnerChanged", OwnerChangedMessage),
                new AgreementVerificationBlockerDto("Agreement.AlreadyEnded", AlreadyEndedMessage),
                new AgreementVerificationBlockerDto("Agreement.Conflict", ConflictMessage),
            ],
            result.Value.Blockers);
        Assert.Equal(
            vehicle.VerificationBlockers(pending.Id, Later).Select(b => (b.Code, b.Message)),
            result.Value.Blockers.Select(b => (b.Code, b.Message)));
        await AssertVerifyFailsWithAsync(harness, vehicle.Id, pending.Id, result.Value.Blockers[0]);
    }

    [Fact]
    public async Task Unknown_or_mismatched_ids_are_not_found_like_the_review_detail_and_verify()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var agreement = Pending(vehicle, AgreementType.Lease, Today);
        harness.SignInNewUser();
        var otherVehicle = await harness.RegisterAsync(plate: "51C-999.99");
        var verification = harness.Verification();

        var cases = new (Guid VehicleId, Guid AgreementId, string Code)[]
        {
            (Guid.CreateVersion7(), agreement.Id, "Vehicle.NotFound"),
            (vehicle.Id, Guid.CreateVersion7(), "Agreement.NotFound"),
            (otherVehicle.Id, agreement.Id, "Agreement.NotFound"),
        };
        foreach (var (vehicleId, agreementId, code) in cases)
        {
            var result = await verification.GetAgreementVerificationEligibilityAsync(vehicleId, agreementId, None);
            Assert.Equal((code, ErrorType.NotFound), (result.Error!.Code, result.Error.Type));
            Assert.Equal(result.Error, (await verification.GetAgreementForReviewAsync(vehicleId, agreementId, None)).Error);
            Assert.Equal(result.Error, (await verification.VerifyAgreementAsync(vehicleId, agreementId, None)).Error);
        }

        // As verify does, the agreement is looked up before the evaluation: an unknown agreement on a decommissioned
        // vehicle is not found, not a decommissioned blocker.
        vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);
        var decommissioned = await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, Guid.CreateVersion7(), None);
        Assert.Equal(VehicleErrors.AgreementNotFound, decommissioned.Error);
        Assert.Equal(decommissioned.Error, (await verification.VerifyAgreementAsync(vehicle.Id, Guid.CreateVersion7(), None)).Error);
        Assert.Equal(
            [new AgreementVerificationBlockerDto("Vehicle.Decommissioned", "The vehicle is decommissioned and cannot be changed.")],
            (await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None)).Value.Blockers);
    }

    /// <summary>
    /// The clock moves on at every read, across the end of the agreement's last UTC day. A second read would evaluate after
    /// the end date and report it ended, or report a different evaluation time.
    /// </summary>
    [Fact]
    public async Task The_clock_is_read_once_and_that_instant_is_both_the_evaluation_time_and_evaluated_at()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var agreement = Pending(vehicle, AgreementType.Lease, Today, Today);
        var lastSecond = new DateTimeOffset(2026, 12, 1, 23, 59, 59, TimeSpan.Zero);
        var clock = new SteppingClock(lastSecond, TimeSpan.FromSeconds(1));
        harness.SignInNewUser();

        var result = await HandlerWith(harness, clock).GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None);

        Assert.Equal(1, clock.Reads);
        Assert.Equal(lastSecond, result.Value.EvaluatedAt);
        Assert.Equal(TimeSpan.Zero, result.Value.EvaluatedAt.Offset);
        Assert.True(result.Value.CanVerify);
        Assert.Empty(vehicle.VerificationBlockers(agreement.Id, result.Value.EvaluatedAt));
        Assert.NotEmpty(vehicle.VerificationBlockers(agreement.Id, result.Value.EvaluatedAt.AddSeconds(1)));
    }

    [Fact]
    public async Task Nothing_is_saved_audited_or_changed_whatever_the_outcome()
    {
        var (harness, vehicle, _) = await OwnedVehicleAsync();
        var lapsed = Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(5));
        var pending = Pending(vehicle, AgreementType.Lease, Today);
        var ended = Pending(vehicle, AgreementType.ServiceContract, Today.AddDays(1), Today.AddDays(2));
        vehicle.VerifyOperatingAgreement(lapsed.Id, PlatformOperator, Now);
        harness.Clock.UtcNow = Later;
        harness.SignInNewUser();
        var saves = harness.Store.SaveCount;
        var auditEntries = harness.Store.AuditEntries.Count;
        var before = Snapshot(vehicle);
        var verification = harness.Verification();

        Assert.True((await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, pending.Id, None)).Value.CanVerify);
        Assert.False((await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, ended.Id, None)).Value.CanVerify);
        Assert.False((await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, lapsed.Id, None)).Value.CanVerify);
        Assert.True((await verification.GetAgreementVerificationEligibilityAsync(vehicle.Id, Guid.CreateVersion7(), None)).IsFailure);
        Assert.True((await verification.GetAgreementVerificationEligibilityAsync(Guid.CreateVersion7(), pending.Id, None)).IsFailure);

        Assert.Equal(saves, harness.Store.SaveCount);
        Assert.Equal(auditEntries, harness.Store.AuditEntries.Count);
        Assert.Equal(before, Snapshot(vehicle));

        // The lapsed agreement is read as expired but still stored as active: only a change of the vehicle stores it.
        Assert.Equal(AgreementStatus.Active, lapsed.Status);
        Assert.Equal(AgreementStatus.Expired, lapsed.StatusOn(Text.UtcDate(Later)));
    }

    /// <summary>
    /// Parties and the creator may not review the agreement (<c>CanReview</c> false), an unrelated reviewer may, and a caller
    /// may not even be resolvable: the eligibility is the same for all of them.
    /// </summary>
    [Fact]
    public async Task The_answer_does_not_depend_on_the_caller_or_on_whether_they_may_review()
    {
        var (harness, vehicle, owner) = await OwnedVehicleAsync();
        var operatorUser = harness.NewUser();
        var agreement = vehicle.CreateOperatingAgreement(PartyReference.User(operatorUser), AgreementType.Lease, Today, null, null, owner, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        var reviewer = harness.NewUser();

        var answers = new List<(bool CanVerify, string Blockers, DateTimeOffset EvaluatedAt)>();
        foreach (var (user, canReview) in new[] { (owner, false), (operatorUser, false), (reviewer, true) })
        {
            harness.SignIn(user);
            Assert.Equal(canReview, (await harness.Verification().GetAgreementForReviewAsync(vehicle.Id, agreement.Id, None)).Value.CanReview);
            answers.Add(Flatten((await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None)).Value));
        }

        // No current user at all: resolving a caller would fail, so the handler must not resolve one.
        harness.CurrentUser.UserId = null;
        answers.Add(Flatten((await harness.Verification().GetAgreementVerificationEligibilityAsync(vehicle.Id, agreement.Id, None)).Value));

        Assert.All(answers, a => Assert.Equal((true, "", Now), a));
    }

    private static async Task AssertVerifyFailsWithAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId, AgreementVerificationBlockerDto first)
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => harness.Verification().VerifyAgreementAsync(vehicleId, agreementId, None));
        Assert.Equal((first.Code, first.Message), (exception.Code, exception.Message));
    }

    private static (bool, string, DateTimeOffset) Flatten(AgreementVerificationEligibilityDto dto) =>
        (dto.CanVerify, string.Join(",", dto.Blockers.Select(b => b.Code)), dto.EvaluatedAt);

    private static VerificationHandler HandlerWith(VehiclesTestHarness harness, IDateTimeProvider clock) =>
        new(harness.Store, harness.Store, new VehicleCallerResolver(harness.CurrentUser, harness.Organizations), harness.Store, harness.Store, harness.Store, clock, NullLogger<VerificationHandler>.Instance);

    /// <summary>A vehicle registered by a user whose ownership a platform operator verified; that user stays signed in.</summary>
    private static async Task<(VehiclesTestHarness Harness, Vehicle Vehicle, Guid Owner)> OwnedVehicleAsync()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        return (harness, vehicle, owner);
    }

    private static VehicleOperatingAgreement Pending(Vehicle vehicle, AgreementType type, DateOnly start, DateOnly? end = null)
    {
        var agreement = vehicle.CreateOperatingAgreement(PartyReference.Organization(Guid.CreateVersion7()), type, start, end, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        return agreement;
    }

    private static void TransferOwnership(Vehicle vehicle)
    {
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);
    }

    private static string Snapshot(Vehicle vehicle) =>
        $"{vehicle.Status}|{vehicle.UpdatedAt:O}|{vehicle.DomainEvents.Count}|"
        + string.Join(";", vehicle.Ownerships.Select(o => $"{o.Id}|{o.Status}|{o.UpdatedAt:O}")) + "|"
        + string.Join(";", vehicle.OperatingAgreements.Select(a => $"{a.Id}|{a.Status}|{a.UpdatedAt:O}|{a.VerifiedAt:O}|{a.VerifiedByUserId}|{a.TerminatedAt:O}"));

    /// <summary>A clock that moves on by <paramref name="step"/> after every read, and counts the reads.</summary>
    private sealed class SteppingClock(DateTimeOffset start, TimeSpan step) : IDateTimeProvider
    {
        public int Reads { get; private set; }

        public DateTimeOffset UtcNow => start + (step * Reads++);
    }
}
