using BuildingBlocks.Domain;
using Vehicles.Domain.Agreements;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

/// <summary>
/// <see cref="Vehicle.VerificationBlockers"/> reports, without changing anything, what would make
/// <see cref="Vehicle.VerifyOperatingAgreement"/> refuse an agreement: the same checks in the same order, all of them except
/// after a decommissioned vehicle or an agreement not pending verification.
/// </summary>
public sealed class AgreementVerificationBlockersTests
{
    private const string Decommissioned = "Vehicle.Decommissioned";
    private const string NotPending = "Agreement.NotPending";
    private const string OwnerChanged = "Agreement.OwnerChanged";
    private const string AlreadyEnded = "Agreement.AlreadyEnded";
    private const string Conflict = "Agreement.Conflict";

    /// <summary>Ten days after <see cref="Now"/>.</summary>
    private static readonly DateTimeOffset Later = Now.AddDays(10);

    public static TheoryData<string> Scenarios => [.. ScenarioFactories.Keys];

    private static readonly Dictionary<string, Func<Scenario>> ScenarioFactories = new()
    {
        ["pending"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, Pending(vehicle, AgreementType.Lease, Today).Id, Now);
        },
        ["pending next to a lapsed exclusive agreement"] = () => WithLapsedLease(out _),
        ["pending service contract next to an active service contract"] = () =>
        {
            var vehicle = Owned();
            var active = Pending(vehicle, AgreementType.ServiceContract, Today);
            var pending = Pending(vehicle, AgreementType.ServiceContract, Today);
            vehicle.VerifyOperatingAgreement(active.Id, PlatformOperator, Now);
            return new(vehicle, pending.Id, Now);
        },
        ["pending after an active exclusive agreement ends"] = () =>
        {
            var vehicle = Owned();
            Active(vehicle, AgreementType.Lease, Today, Today.AddDays(5));
            return new(vehicle, Pending(vehicle, AgreementType.Lease, Today.AddDays(6)).Id, Now);
        },
        ["pending, ends today"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(10)).Id, Later);
        },
        ["decommissioned"] = () =>
        {
            var vehicle = Owned();
            var pending = Pending(vehicle, AgreementType.Lease, Today);
            vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);
            return new(vehicle, pending.Id, Now);
        },
        ["decommissioned, unknown agreement"] = () =>
        {
            var vehicle = Owned();
            vehicle.ChangeStatus(VehicleStatus.Decommissioned, OwnerUser, Now);
            return new(vehicle, Guid.CreateVersion7(), Now);
        },
        ["draft"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, vehicle.CreateOperatingAgreement(NewOperator(), AgreementType.Lease, Today, null, null, OwnerUser, Now).Id, Now);
        },
        ["active"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, Active(vehicle, AgreementType.Lease, Today).Id, Now);
        },
        ["active past its end date (stored active, read as expired)"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, Active(vehicle, AgreementType.Lease, Today, Today.AddDays(5)).Id, Later);
        },
        ["rejected"] = () =>
        {
            var vehicle = Owned();
            var agreement = Pending(vehicle, AgreementType.Lease, Today);
            vehicle.RejectOperatingAgreement(agreement.Id, PlatformOperator, "Unreadable scan.", Now);
            return new(vehicle, agreement.Id, Now);
        },
        ["terminated"] = () =>
        {
            var vehicle = Owned();
            var agreement = Pending(vehicle, AgreementType.Lease, Today);
            vehicle.TerminateOperatingAgreement(agreement.Id, OwnerUser, null, Now);
            return new(vehicle, agreement.Id, Now);
        },
        ["draft, owner changed and ended"] = () =>
        {
            var vehicle = Owned();
            var draft = vehicle.CreateOperatingAgreement(NewOperator(), AgreementType.Lease, Today, Today.AddDays(5), null, OwnerUser, Now);
            TransferOwnership(vehicle);
            return new(vehicle, draft.Id, Later);
        },
        ["owner changed"] = () =>
        {
            var vehicle = Owned();
            var pending = Pending(vehicle, AgreementType.Lease, Today);
            TransferOwnership(vehicle);
            return new(vehicle, pending.Id, Now);
        },
        ["ended"] = () =>
        {
            var vehicle = Owned();
            return new(vehicle, Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(5)).Id, Later);
        },
        ["exclusive conflict"] = () => WithConflict(AgreementType.Lease, AgreementType.Lease),
        ["service contract against an active lease"] = () => WithConflict(AgreementType.Lease, AgreementType.ServiceContract),
        ["lease against an active service contract"] = () => WithConflict(AgreementType.ServiceContract, AgreementType.Lease),
        ["owner changed, ended and conflicting"] = () => WithAllRemainingBlockers(),
        ["ends on the UTC date, local date already the next day"] = () =>
            EndingToday(new DateTimeOffset(2026, 12, 2, 6, 59, 59, TimeSpan.FromHours(7))),
        ["ended by UTC, local date still the end date"] = () =>
            EndingToday(new DateTimeOffset(2026, 12, 1, 20, 0, 0, TimeSpan.FromHours(-5))),
        ["conflict on the last UTC day of the active agreement"] = () =>
            WithConflictLapsingToday(new DateTimeOffset(2026, 12, 1, 23, 59, 59, TimeSpan.Zero)),
        ["conflict gone at UTC midnight"] = () =>
            WithConflictLapsingToday(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero)),
    };

    [Fact]
    public void A_decommissioned_vehicle_is_the_only_blocker()
    {
        var scenario = ScenarioFactories["decommissioned"]();
        Assert.Equal([Decommissioned], Codes(scenario));

        // Verification refuses a decommissioned vehicle before looking the agreement up, and so does the evaluation.
        Assert.Equal([Decommissioned], Codes(ScenarioFactories["decommissioned, unknown agreement"]()));
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("active")]
    [InlineData("active past its end date (stored active, read as expired)")]
    [InlineData("rejected")]
    [InlineData("terminated")]
    public void An_agreement_not_stored_as_pending_verification_is_blocked_as_not_pending(string name) =>
        Assert.Equal([NotPending], Codes(ScenarioFactories[name]()));

    [Fact]
    public void Not_pending_hides_the_checks_that_follow_it()
    {
        // The draft also has a changed owner and has ended: verification stops at the status, so does the evaluation.
        Assert.Equal([NotPending], Codes(ScenarioFactories["draft, owner changed and ended"]()));
    }

    [Fact]
    public void A_change_of_verified_owner_blocks_the_agreement() =>
        Assert.Equal([OwnerChanged], Codes(ScenarioFactories["owner changed"]()));

    [Fact]
    public void An_agreement_past_its_end_date_is_blocked_and_the_end_date_is_inclusive()
    {
        Assert.Equal([AlreadyEnded], Codes(ScenarioFactories["ended"]()));
        Assert.Empty(Codes(ScenarioFactories["pending, ends today"]()));
    }

    [Theory]
    [InlineData("exclusive conflict")]
    [InlineData("service contract against an active lease")]
    [InlineData("lease against an active service contract")]
    public void An_overlapping_active_agreement_with_incompatible_rights_is_a_conflict(string name) =>
        Assert.Equal([Conflict], Codes(ScenarioFactories[name]()));

    [Theory]
    [InlineData("pending service contract next to an active service contract")]
    [InlineData("pending after an active exclusive agreement ends")]
    public void Compatible_or_non_overlapping_agreements_do_not_block(string name) =>
        Assert.Empty(Codes(ScenarioFactories[name]()));

    [Fact]
    public void All_remaining_blockers_are_reported_in_verification_order_with_its_messages()
    {
        var scenario = ScenarioFactories["owner changed, ended and conflicting"]();

        var blockers = scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At);

        Assert.Equal(
            [
                new AgreementVerificationBlocker(OwnerChanged, "The vehicle's verified owner is no longer the party that granted this agreement."),
                new AgreementVerificationBlocker(AlreadyEnded, "The agreement's end date has passed."),
                new AgreementVerificationBlocker(Conflict, "An active agreement already grants incompatible operating rights for an overlapping period."),
            ],
            blockers);
    }

    [Theory]
    [InlineData("ends on the UTC date, local date already the next day", new string[0])]
    [InlineData("ended by UTC, local date still the end date", new[] { AlreadyEnded })]
    [InlineData("conflict on the last UTC day of the active agreement", new[] { Conflict })]
    [InlineData("conflict gone at UTC midnight", new string[0])]
    public void Dates_are_compared_on_the_UTC_date_of_now(string name, string[] expected) =>
        Assert.Equal(expected, Codes(ScenarioFactories[name]()));

    [Fact]
    public void Evaluation_changes_nothing_and_leaves_lapsed_agreements_stored_as_active()
    {
        var scenario = WithLapsedLease(out var lapsed);
        var before = Snapshot.Of(scenario.Vehicle);
        Assert.Equal(AgreementStatus.Active, lapsed.Status);

        Assert.Empty(scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At));
        Assert.Empty(scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At));

        Assert.Equal(AgreementStatus.Active, lapsed.Status);
        Assert.Equal(AgreementStatus.Expired, lapsed.StatusOn(Text.UtcDate(scenario.At)));
        Assert.Equal(before, Snapshot.Of(scenario.Vehicle));
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void Evaluation_never_changes_the_vehicle(string name)
    {
        var scenario = ScenarioFactories[name]();
        var before = Snapshot.Of(scenario.Vehicle);

        scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At);

        Assert.Equal(before, Snapshot.Of(scenario.Vehicle));
    }

    /// <summary>
    /// The equivalence that makes the evaluation trustworthy. Verification stores the expiry of lapsed agreements before its
    /// checks, so it runs last, on the same vehicle the evaluation saw unchanged (and, independently, on a twin built the
    /// same way that was never evaluated). No blockers exactly when verification succeeds; otherwise verification fails
    /// with the first blocker's code and message.
    /// </summary>
    [Theory]
    [MemberData(nameof(Scenarios))]
    public void The_first_blocker_is_what_verification_fails_with_and_no_blockers_means_it_succeeds(string name)
    {
        var scenario = ScenarioFactories[name]();
        var before = Snapshot.Of(scenario.Vehicle);
        var blockers = scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At);
        Assert.Equal(before, Snapshot.Of(scenario.Vehicle));

        AssertVerificationMatches(blockers, scenario);
        AssertVerificationMatches(blockers, ScenarioFactories[name]());
    }

    private static void AssertVerificationMatches(IReadOnlyList<AgreementVerificationBlocker> blockers, Scenario scenario)
    {
        var verify = () => scenario.Vehicle.VerifyOperatingAgreement(scenario.AgreementId, PlatformOperator, scenario.At);
        if (blockers.Count == 0)
        {
            Assert.Equal(AgreementStatus.Active, verify().Status);
        }
        else
        {
            var exception = Assert.Throws<DomainException>(verify);
            Assert.Equal(blockers[0].Code, exception.Code);
            Assert.Equal(blockers[0].Message, exception.Message);
        }
    }

    private static string[] Codes(Scenario scenario) =>
        [.. scenario.Vehicle.VerificationBlockers(scenario.AgreementId, scenario.At).Select(b => b.Code)];

    private static PartyReference NewOperator() => PartyReference.Organization(Guid.CreateVersion7());

    private static VehicleOperatingAgreement Pending(Vehicle vehicle, AgreementType type, DateOnly start, DateOnly? end = null)
    {
        var agreement = vehicle.CreateOperatingAgreement(NewOperator(), type, start, end, null, OwnerUser, Now);
        vehicle.SubmitOperatingAgreement(agreement.Id, Now);
        return agreement;
    }

    private static VehicleOperatingAgreement Active(Vehicle vehicle, AgreementType type, DateOnly start, DateOnly? end = null) =>
        vehicle.VerifyOperatingAgreement(Pending(vehicle, type, start, end).Id, PlatformOperator, Now);

    private static void TransferOwnership(Vehicle vehicle)
    {
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);
    }

    /// <summary>A pending lease next to an active lease that ended five days before <see cref="Later"/> (still stored as active).</summary>
    private static Scenario WithLapsedLease(out VehicleOperatingAgreement lapsed)
    {
        var vehicle = Owned();
        lapsed = Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(5));
        var pending = Pending(vehicle, AgreementType.Lease, Today);
        vehicle.VerifyOperatingAgreement(lapsed.Id, PlatformOperator, Now);
        return new(vehicle, pending.Id, Later);
    }

    /// <summary>Both submitted while neither was active, then the first verified: the second now conflicts unless compatible.</summary>
    private static Scenario WithConflict(AgreementType activeType, AgreementType pendingType)
    {
        var vehicle = Owned();
        var active = Pending(vehicle, activeType, Today);
        var pending = Pending(vehicle, pendingType, Today.AddDays(3));
        vehicle.VerifyOperatingAgreement(active.Id, PlatformOperator, Now);
        return new(vehicle, pending.Id, Now);
    }

    private static Scenario WithConflictLapsingToday(DateTimeOffset at)
    {
        var vehicle = Owned();
        var active = Pending(vehicle, AgreementType.Lease, Today, Today);
        var pending = Pending(vehicle, AgreementType.Lease, Today);
        vehicle.VerifyOperatingAgreement(active.Id, PlatformOperator, Now);
        return new(vehicle, pending.Id, at);
    }

    private static Scenario WithAllRemainingBlockers()
    {
        var vehicle = Owned();
        var active = Pending(vehicle, AgreementType.Lease, Today);
        var pending = Pending(vehicle, AgreementType.Lease, Today, Today.AddDays(5));
        vehicle.VerifyOperatingAgreement(active.Id, PlatformOperator, Now);
        TransferOwnership(vehicle);
        return new(vehicle, pending.Id, Later);
    }

    /// <summary>A pending agreement ending on <see cref="Today"/> (2026-12-01).</summary>
    private static Scenario EndingToday(DateTimeOffset at)
    {
        var vehicle = Owned();
        return new(vehicle, Pending(vehicle, AgreementType.Lease, Today, Today).Id, at);
    }

    private sealed record Scenario(Vehicle Vehicle, Guid AgreementId, DateTimeOffset At);

    /// <summary>Everything a change of the aggregate could touch, compared by value.</summary>
    private sealed record Snapshot(string Vehicle, string Ownerships, string Agreements)
    {
        public static Snapshot Of(Vehicle vehicle) => new(
            $"{vehicle.Status}|{vehicle.UpdatedAt:O}|{vehicle.DomainEvents.Count}",
            string.Join(";", vehicle.Ownerships.Select(o => $"{o.Id}|{o.Status}|{o.UpdatedAt:O}")),
            string.Join(";", vehicle.OperatingAgreements.Select(a =>
                $"{a.Id}|{a.Status}|{a.UpdatedAt:O}|{a.VerifiedAt:O}|{a.VerifiedByUserId}|{a.TerminatedAt:O}|{a.RejectionReason}")));
    }
}
