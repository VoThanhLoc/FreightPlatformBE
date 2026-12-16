using BuildingBlocks.Application.Results;
using Organizations.Contracts;
using Vehicles.Application.Agreements;
using Vehicles.Application.Common;
using Vehicles.Application.Ownerships;
using Vehicles.Domain.Audit;
using Vehicles.Domain.Common;
using Vehicles.Domain.Vehicles;
using Vehicles.UnitTests.Support;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Application;

/// <summary>
/// Agreement history: the recorded audit events of one agreement, oldest first, readable by exactly the callers who may
/// read the agreement (party route), or by a platform reviewer with the review detail's 404 rules (platform route).
/// </summary>
public sealed class AgreementHistoryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task The_party_history_follows_exactly_the_agreement_detail_access_rule()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.NewOrganization();
        var ownerOwner = harness.SignIn(harness.NewMember(owner, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(owner);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var carrier = harness.NewOrganization();
        var individualOperator = harness.NewUser();
        var carrierAgreement = await ActiveAsync(harness, vehicle, "ORGANIZATION", null, carrier);
        var otherAgreement = await ActiveAsync(harness, vehicle, "USER", individualOperator, null);
        var removed = harness.NewMember(owner, OrganizationRoleCodes.Admin);
        Assert.True(harness.Organizations.Memberships.Remove((owner, removed)));

        // Another vehicle with its own agreement, managed by someone else, for the mismatch cases.
        var otherOwner = harness.SignInNewUser();
        var otherVehicle = await harness.RegisterAsync(plate: "29C-555.55");
        await harness.VerifyPendingOwnershipAsync(otherVehicle);
        var foreignAgreement = await ActiveAsync(harness, otherVehicle, "USER", harness.NewUser(), null);

        var expected = new (Guid User, string? Code)[]
        {
            (ownerOwner, null),
            (harness.NewMember(owner, OrganizationRoleCodes.Admin), null),
            (harness.NewMember(owner, OrganizationRoleCodes.Manager), null),
            (harness.NewMember(owner, OrganizationRoleCodes.Dispatcher), null),
            (harness.NewMember(owner, OrganizationRoleCodes.Accountant), null),
            (harness.NewMember(owner, OrganizationRoleCodes.Driver), "Vehicle.Forbidden"),
            (harness.NewMember(owner, OrganizationRoleCodes.Member), "Vehicle.Forbidden"),
            (harness.NewMember(carrier, OrganizationRoleCodes.Owner), null),
            (harness.NewMember(carrier, OrganizationRoleCodes.Dispatcher), null),
            (harness.NewMember(carrier, OrganizationRoleCodes.Driver), "Vehicle.Forbidden"),
            (harness.NewMember(carrier, OrganizationRoleCodes.Member), "Vehicle.Forbidden"),
            (individualOperator, "Vehicle.Forbidden"),
            (removed, "Vehicle.NotFound"),
            (harness.NewUser(), "Vehicle.NotFound"),
            (otherOwner, "Vehicle.NotFound"),
        };
        foreach (var (user, code) in expected)
        {
            harness.SignIn(user);
            await AssertSameAsDetailAsync(harness, vehicle.Id, carrierAgreement, code);
        }

        // The individual operator reads its own agreement; members of a suspended operator organization still read.
        harness.SignIn(individualOperator);
        await AssertSameAsDetailAsync(harness, vehicle.Id, otherAgreement, null);
        harness.SetOrganizationStatus(carrier, OrganizationStatusCodes.Suspended);
        harness.SignIn(harness.NewMember(carrier, OrganizationRoleCodes.Dispatcher));
        await AssertSameAsDetailAsync(harness, vehicle.Id, carrierAgreement, null);

        // Mismatched and unknown ids: the detail's 404s.
        harness.SignIn(ownerOwner);
        await AssertSameAsDetailAsync(harness, vehicle.Id, foreignAgreement, "Agreement.NotFound");
        await AssertSameAsDetailAsync(harness, vehicle.Id, Guid.CreateVersion7(), "Agreement.NotFound");
        await AssertSameAsDetailAsync(harness, otherVehicle.Id, carrierAgreement, "Vehicle.NotFound");
        await AssertSameAsDetailAsync(harness, Guid.CreateVersion7(), carrierAgreement, "Vehicle.NotFound");
    }

    [Fact]
    public async Task The_previous_owner_and_the_original_operator_keep_reading_the_history_like_the_detail()
    {
        var harness = new VehiclesTestHarness();
        var seller = harness.NewOrganization();
        harness.SignIn(harness.NewMember(seller, OrganizationRoleCodes.Owner));
        var vehicle = await harness.RegisterAsync(seller);
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var operatorUser = harness.NewUser();
        var agreement = await ActiveAsync(harness, vehicle, "USER", operatorUser, null, tick: true);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(1);
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, agreement, "Contract ended.", None)).IsSuccess);
        var buyer = harness.NewUser();
        var transfer = await harness.Ownerships().TransferAsync(new TransferOwnershipCommand(vehicle.Id, "USER", buyer, null, Today, null), None);
        await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyOwnershipAsync(vehicle.Id, transfer.Value.Id, None));

        foreach (var (user, code) in new (Guid, string?)[]
        {
            (harness.NewMember(seller, OrganizationRoleCodes.Owner), null),
            (harness.NewMember(seller, OrganizationRoleCodes.Accountant), null),
            (harness.NewMember(seller, OrganizationRoleCodes.Driver), "Vehicle.Forbidden"),
            (operatorUser, null),
            (buyer, null),
        })
        {
            harness.SignIn(user);
            await AssertSameAsDetailAsync(harness, vehicle.Id, agreement, code);
        }

        harness.SignIn(operatorUser);
        Assert.Equal(
            ["AGREEMENT_CREATED", "AGREEMENT_SUBMITTED", "AGREEMENT_VERIFIED", "AGREEMENT_TERMINATED"],
            (await harness.Agreements().GetHistoryAsync(vehicle.Id, agreement, null, null, None)).Value.Items.Select(e => e.Action));
    }

    [Fact]
    public async Task The_history_holds_only_the_agreements_own_events_oldest_first_with_a_reason_only_on_termination()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var steps = 0;
        void Tick() => harness.Clock.UtcNow = Now.AddMinutes(++steps);

        Tick();
        var terminated = await CreateAsync(harness, vehicle, "USER", harness.NewUser(), null);
        var draft = await CreateAsync(harness, vehicle, "USER", harness.NewUser(), null);
        var rejected = await CreateAsync(harness, vehicle, "USER", harness.NewUser(), null);
        var decommissioned = await CreateAsync(harness, vehicle, "USER", harness.NewUser(), null);
        Tick();
        foreach (var id in new[] { terminated, rejected, decommissioned })
        {
            Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, id, None)).IsSuccess);
        }

        Tick();
        var reviewer = harness.NewUser();
        harness.SignIn(reviewer);
        Assert.True((await harness.Verification().VerifyAgreementAsync(vehicle.Id, terminated, None)).IsSuccess);
        Assert.True((await harness.Verification().VerifyAgreementAsync(vehicle.Id, decommissioned, None)).IsSuccess);
        Assert.True((await harness.Verification().RejectAgreementAsync(vehicle.Id, rejected, "Missing contract.", None)).IsSuccess);
        harness.SignIn(owner);

        // Vehicle and ownership events in between belong to no agreement.
        Tick();
        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "INACTIVE", None)).IsSuccess);
        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "ACTIVE", None)).IsSuccess);
        Tick();
        Assert.True((await harness.Agreements().TerminateAsync(vehicle.Id, terminated, "  Ended   early. ", None)).IsSuccess);
        Tick();
        Assert.True((await harness.Commands().ChangeStatusAsync(vehicle.Id, "DECOMMISSIONED", None)).IsSuccess);

        var history = await HistoryAsync(harness, vehicle.Id, terminated);
        Assert.Equal(
            [("AGREEMENT_CREATED", owner, (string?)null, 1), ("AGREEMENT_SUBMITTED", owner, null, 2), ("AGREEMENT_VERIFIED", reviewer, null, 3), ("AGREEMENT_TERMINATED", owner, "Ended early.", 5)],
            history.Select(e => (e.Action, e.ActorUserId, e.Reason, Minutes(e.OccurredAt))));

        // A rejection is recorded without its reason: the reason stays an agreement fact and is not made up here.
        Assert.Equal(
            [("AGREEMENT_CREATED", (string?)null), ("AGREEMENT_SUBMITTED", null), ("AGREEMENT_REJECTED", null)],
            (await HistoryAsync(harness, vehicle.Id, rejected)).Select(e => (e.Action, e.Reason)));
        Assert.Equal(
            [("AGREEMENT_CREATED", (string?)null), ("AGREEMENT_TERMINATED", "Vehicle decommissioned.")],
            (await HistoryAsync(harness, vehicle.Id, draft)).Select(e => (e.Action, e.Reason)));
        Assert.Equal(
            [("AGREEMENT_CREATED", owner, 1), ("AGREEMENT_SUBMITTED", owner, 2), ("AGREEMENT_VERIFIED", reviewer, 3), ("AGREEMENT_TERMINATED", owner, 6)],
            (await HistoryAsync(harness, vehicle.Id, decommissioned)).Select(e => (e.Action, e.ActorUserId, Minutes(e.OccurredAt))));

        // Every returned entry is a real audit entry of that agreement; the status change at the same instant is not.
        foreach (var id in new[] { terminated, draft, rejected, decommissioned })
        {
            var entries = harness.Store.AuditEntries.Where(e => e.TargetResourceId == id).ToDictionary(e => e.Id);
            Assert.All(await HistoryAsync(harness, vehicle.Id, id), e => Assert.Equal(EnumCode.ToCode(entries[e.Id].Action), e.Action));
        }

        Assert.Contains(harness.Store.AuditEntries, e => e.Action == VehicleAuditAction.VehicleStatusChanged && Minutes(e.OccurredAt) == 6);
    }

    [Fact]
    public async Task Paging_is_stable_validated_first_and_an_agreement_without_entries_gives_an_empty_page()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var agreement = await ActiveAsync(harness, vehicle, "USER", harness.NewUser(), null);
        var all = await HistoryAsync(harness, vehicle.Id, agreement);
        Assert.Equal(3, all.Count);

        var pages = new List<AgreementHistoryEntryDto>();
        for (var page = 1; page <= 4; page++)
        {
            var result = (await harness.Agreements().GetHistoryAsync(vehicle.Id, agreement, page, 1, None)).Value;
            Assert.Equal((page, 1, 3, 3), (result.Page, result.PageSize, result.TotalCount, result.TotalPages));
            pages.AddRange(result.Items);
        }

        Assert.Equal(all, pages);
        Assert.Equal(20, (await harness.Agreements().GetHistoryAsync(vehicle.Id, agreement, null, null, None)).Value.PageSize);

        // Invalid paging is refused before anything is loaded, so it tells nothing about the vehicle.
        harness.SignInNewUser();
        foreach (var (page, size) in new (int?, int?)[] { (0, null), (null, 0), (null, PageRequest.MaxPageSize + 1) })
        {
            Assert.Equal("Paging.Invalid", (await harness.Agreements().GetHistoryAsync(Guid.CreateVersion7(), agreement, page, size, None)).Error!.Code);
            Assert.Equal("Paging.Invalid", (await harness.Verification().GetAgreementHistoryForReviewAsync(Guid.CreateVersion7(), agreement, page, size, None)).Error!.Code);
        }

        // An agreement with no recorded entry (none is written outside the use cases) is an empty page, not a 404.
        harness.Store.AuditEntries.RemoveAll(e => e.TargetResourceId == agreement);
        harness.SignIn(owner);
        var empty = (await harness.Agreements().GetHistoryAsync(vehicle.Id, agreement, null, null, None)).Value;
        Assert.Equal((0, 0), (empty.Items.Count, empty.TotalCount));
    }

    [Fact]
    public async Task The_platform_history_needs_no_relation_and_uses_the_review_detail_404s()
    {
        var harness = new VehiclesTestHarness();
        var owner = harness.SignInNewUser();
        var vehicle = await harness.RegisterAsync();
        await harness.VerifyPendingOwnershipAsync(vehicle);
        var pending = await CreateAsync(harness, vehicle, "USER", harness.NewUser(), null);
        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, pending, None)).IsSuccess);
        var otherVehicle = await harness.RegisterAsync(plate: "29C-555.55");
        await harness.VerifyPendingOwnershipAsync(otherVehicle);
        var partyView = await HistoryAsync(harness, vehicle.Id, pending);
        var audits = harness.Store.AuditEntries.Count;
        var saves = harness.Store.SaveCount;

        // An unrelated reviewer, and the owner itself (a party may read, like the review detail): the same entries.
        foreach (var reviewer in new[] { harness.NewUser(), owner })
        {
            harness.SignIn(reviewer);
            Assert.Equal(partyView, (await harness.Verification().GetAgreementHistoryForReviewAsync(vehicle.Id, pending, null, null, None)).Value.Items);
        }

        harness.SignInNewUser();
        foreach (var (vehicleId, agreementId, code) in new[]
        {
            (Guid.CreateVersion7(), pending, "Vehicle.NotFound"),
            (vehicle.Id, Guid.CreateVersion7(), "Agreement.NotFound"),
            (otherVehicle.Id, pending, "Agreement.NotFound"),
        })
        {
            var detail = await harness.Verification().GetAgreementForReviewAsync(vehicleId, agreementId, None);
            var history = await harness.Verification().GetAgreementHistoryForReviewAsync(vehicleId, agreementId, null, null, None);
            Assert.Equal((code, code), (detail.Error!.Code, history.Error!.Code));
        }

        // Reading writes nothing.
        Assert.Equal((audits, saves), (harness.Store.AuditEntries.Count, harness.Store.SaveCount));
    }

    /// <summary>The history answers exactly like the agreement detail for the signed-in caller.</summary>
    private static async Task AssertSameAsDetailAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId, string? expectedCode)
    {
        var detail = await harness.Agreements().GetAsync(vehicleId, agreementId, None);
        var history = await harness.Agreements().GetHistoryAsync(vehicleId, agreementId, null, null, None);
        Assert.Equal(expectedCode, detail.Error?.Code);
        Assert.Equal(expectedCode, history.Error?.Code);
        if (expectedCode is null)
        {
            Assert.NotEmpty(history.Value.Items);
            Assert.All(history.Value.Items, e => Assert.Contains(harness.Store.AuditEntries, a => a.Id == e.Id && a.TargetResourceId == agreementId));
        }
    }

    private static async Task<IReadOnlyList<AgreementHistoryEntryDto>> HistoryAsync(VehiclesTestHarness harness, Guid vehicleId, Guid agreementId)
    {
        Result<PagedResult<AgreementHistoryEntryDto>> result = await harness.Agreements().GetHistoryAsync(vehicleId, agreementId, null, null, None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value.Items;
    }

    private static int Minutes(DateTimeOffset at) => (int)(at - Now).TotalMinutes;

    private static async Task<Guid> CreateAsync(VehiclesTestHarness harness, Vehicle vehicle, string operatorType, Guid? operatorUser, Guid? operatorOrganization)
    {
        var created = await harness.Agreements().CreateAsync(new CreateAgreementCommand(vehicle.Id, "SERVICE_CONTRACT", operatorType, operatorUser, operatorOrganization, Today, null, null), None);
        Assert.True(created.IsSuccess, created.Error?.Code);
        return created.Value.Id;
    }

    /// <param name="tick">Advances the clock a minute before each step, so the steps are recorded at distinct times.</param>
    private static async Task<Guid> ActiveAsync(VehiclesTestHarness harness, Vehicle vehicle, string operatorType, Guid? operatorUser, Guid? operatorOrganization, bool tick = false)
    {
        var agreementId = await CreateAsync(harness, vehicle, operatorType, operatorUser, operatorOrganization);
        if (tick)
        {
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(1);
        }

        Assert.True((await harness.Agreements().SubmitAsync(vehicle.Id, agreementId, None)).IsSuccess);
        if (tick)
        {
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(1);
        }

        var verified = await harness.AsPlatformOperatorAsync(() => harness.Verification().VerifyAgreementAsync(vehicle.Id, agreementId, None));
        Assert.True(verified.IsSuccess, verified.Error?.Code);
        return agreementId;
    }
}
