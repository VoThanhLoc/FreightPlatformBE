using Vehicles.Domain.Common;
using Vehicles.Domain.Ownerships;
using static Vehicles.UnitTests.Support.VehicleBuilder;

namespace Vehicles.UnitTests.Domain;

public sealed class OwnershipTests
{
    [Fact]
    public void Verifying_the_registration_claim_makes_the_claimant_the_verified_owner()
    {
        var vehicle = Registered();
        var claim = vehicle.VerifyOwnership(vehicle.PendingOwnershipClaim!.Id, PlatformOperator, Now);

        Assert.Equal(OwnershipStatus.Verified, claim.Status);
        Assert.Equal(PlatformOperator, claim.VerifiedByUserId);
        Assert.Equal(Now, claim.VerifiedAt);
        Assert.Same(claim, vehicle.VerifiedOwnership);
        Assert.Null(vehicle.PendingOwnershipClaim);
    }

    [Fact]
    public void Only_one_claim_can_be_pending_and_only_the_registering_party_can_claim_an_unverified_vehicle()
    {
        var vehicle = Registered();
        Fails(() => vehicle.ClaimOwnership(PartyReference.User(OwnerUser), Today, null, OwnerUser, Now), "Ownership.ClaimPending");

        vehicle.RejectOwnership(vehicle.PendingOwnershipClaim!.Id, PlatformOperator, "Registration certificate unreadable.", Now);
        Fails(() => vehicle.ClaimOwnership(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now), "Ownership.ClaimantMismatch");
        Fails(() => vehicle.ClaimOwnership(PartyReference.User(OwnerUser), Today.AddDays(1), null, OwnerUser, Now), "Ownership.StartInFuture");

        var second = vehicle.ClaimOwnership(PartyReference.User(OwnerUser), Today.AddDays(-5), null, OwnerUser, Now);
        Assert.Equal(OwnershipStatus.PendingVerification, second.Status);
        Assert.Equal(2, vehicle.Ownerships.Count);
    }

    [Fact]
    public void A_vehicle_with_a_verified_owner_changes_owner_only_by_transfer()
    {
        var vehicle = Owned();
        Fails(() => vehicle.ClaimOwnership(PartyReference.User(OwnerUser), Today, null, OwnerUser, Now), "Ownership.AlreadyVerified");

        var unverified = Registered();
        Fails(() => unverified.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now), "Ownership.NotVerified");
    }

    [Fact]
    public void A_verified_transfer_ends_the_previous_ownership_the_day_before_and_keeps_history()
    {
        var vehicle = Owned();
        var previous = vehicle.VerifiedOwnership!;
        var buyer = PartyReference.Organization(Guid.CreateVersion7());

        var transfer = vehicle.RequestOwnershipTransfer(buyer, Today, null, OwnerUser, Now);
        Assert.Same(previous, vehicle.VerifiedOwnership);
        Assert.Equal(PartyReference.User(OwnerUser), vehicle.ManagingParty);

        vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now);

        Assert.Equal(OwnershipStatus.Ended, previous.Status);
        Assert.Equal(Today.AddDays(-1), previous.OwnershipEndDate);
        Assert.Same(transfer, vehicle.VerifiedOwnership);
        Assert.Equal(buyer, vehicle.ManagingParty);
        Assert.Equal(2, vehicle.Ownerships.Count);
        Assert.Single(vehicle.Ownerships, o => o.Status == OwnershipStatus.Verified);
    }

    [Fact]
    public void Transfers_cannot_overlap_the_current_period_or_target_the_current_owner()
    {
        var vehicle = Owned();
        var start = vehicle.VerifiedOwnership!.OwnershipStartDate;

        Fails(() => vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), start, null, OwnerUser, Now), "Ownership.PeriodsOverlap");
        Fails(() => vehicle.RequestOwnershipTransfer(PartyReference.User(OwnerUser), Today, null, OwnerUser, Now), "Ownership.TransferToSameOwner");
        Fails(() => vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today.AddDays(1), null, OwnerUser, Now), "Ownership.StartInFuture");

        vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        Fails(() => vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now), "Ownership.ClaimPending");
    }

    [Fact]
    public void A_pending_transfer_can_be_withdrawn_and_reviewed_claims_cannot_be_reviewed_again()
    {
        var vehicle = Owned();
        var transfer = vehicle.RequestOwnershipTransfer(PartyReference.User(Guid.CreateVersion7()), Today, null, OwnerUser, Now);
        vehicle.WithdrawOwnershipClaim(transfer.Id, Now);
        Assert.Equal(OwnershipStatus.Cancelled, transfer.Status);

        Fails(() => vehicle.VerifyOwnership(transfer.Id, PlatformOperator, Now), "Ownership.NotPending");
        Fails(() => vehicle.WithdrawOwnershipClaim(vehicle.VerifiedOwnership!.Id, Now), "Ownership.NotPending");
        Fails(() => vehicle.VerifyOwnership(Guid.CreateVersion7(), PlatformOperator, Now), "Ownership.NotFound");
    }

    [Fact]
    public void A_rejection_needs_a_reason()
    {
        var vehicle = Registered();
        Fails(() => vehicle.RejectOwnership(vehicle.PendingOwnershipClaim!.Id, PlatformOperator, "   ", Now), "Ownership.RejectionReasonInvalid");
    }

    [Fact]
    public void Stored_party_references_must_have_exactly_one_matching_id()
    {
        var id = Guid.CreateVersion7();
        Assert.Equal(PartyReference.User(id), PartyReference.FromColumns(PartyType.User, id, null));
        Assert.Throws<InvalidOperationException>(() => PartyReference.FromColumns(PartyType.User, id, id));
        Assert.Throws<InvalidOperationException>(() => PartyReference.FromColumns(PartyType.Organization, id, null));
        Fails(() => PartyReference.User(Guid.Empty), "Party.IdRequired");
    }
}
