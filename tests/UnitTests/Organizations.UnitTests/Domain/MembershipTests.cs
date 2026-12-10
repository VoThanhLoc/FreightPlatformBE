using BuildingBlocks.Domain;
using Organizations.Domain.Members;
using Organizations.Domain.Organizations;
using Organizations.Domain.Roles;
using static Organizations.UnitTests.Domain.OrganizationTests;

namespace Organizations.UnitTests.Domain;

public sealed class MembershipTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly Organization _organization = NewOrganization();

    private OrganizationMember Owner => _organization.Members.First();

    private OrganizationMember Add(string role = OrganizationRoleCodes.Member, Guid? userId = null) =>
        _organization.AddMember(userId ?? Guid.CreateVersion7(), [Role(_organization, role)], Owner.UserId, Now);

    [Fact]
    public void Added_member_is_active_with_the_granted_roles()
    {
        var member = _organization.AddMember(Guid.CreateVersion7(), [Role(_organization, OrganizationRoleCodes.Dispatcher), Role(_organization, OrganizationRoleCodes.Driver)], Owner.UserId, Now);

        Assert.Equal(OrganizationMemberStatus.Active, member.Status);
        Assert.Equal(Now, member.JoinedAt);
        Assert.Equal([OrganizationRoleCodes.Dispatcher, OrganizationRoleCodes.Driver], _organization.RoleCodesOf(member));
        Assert.All(member.Roles, r => Assert.Equal(Owner.UserId, r.AssignedByUserId));
    }

    [Fact]
    public void A_user_cannot_have_two_current_memberships()
    {
        var member = Add();

        Assert.Equal("OrganizationMember.AlreadyMember", Assert.Throws<DomainException>(() => Add(userId: member.UserId)).Code);

        _organization.SuspendMember(member.Id, Now);
        Assert.Equal("OrganizationMember.AlreadyMember", Assert.Throws<DomainException>(() => Add(userId: member.UserId)).Code);
    }

    [Fact]
    public void A_removed_user_can_join_again_with_a_new_membership_and_history_is_kept()
    {
        var first = Add(OrganizationRoleCodes.Driver);
        _organization.RemoveMember(first.Id, Now);

        var second = Add(OrganizationRoleCodes.Member, first.UserId);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(OrganizationMemberStatus.Removed, first.Status);
        Assert.Equal(Now, first.LeftAt);
        Assert.Single(first.Roles);
        Assert.Same(second, _organization.FindMembershipOf(first.UserId));
        Assert.Null(_organization.FindMember(first.Id));
    }

    [Fact]
    public void Membership_lifecycle_suspend_reactivate_remove()
    {
        var member = Add();

        _organization.SuspendMember(member.Id, Now);
        Assert.Equal(OrganizationMemberStatus.Suspended, member.Status);
        Assert.Equal(Now, member.SuspendedAt);
        Assert.Equal("OrganizationMember.NotActive", Assert.Throws<DomainException>(() => _organization.SuspendMember(member.Id, Now)).Code);

        _organization.ReactivateMember(member.Id, Now);
        Assert.Equal(OrganizationMemberStatus.Active, member.Status);
        Assert.Null(member.SuspendedAt);
        Assert.Equal("OrganizationMember.NotSuspended", Assert.Throws<DomainException>(() => _organization.ReactivateMember(member.Id, Now)).Code);

        _organization.RemoveMember(member.Id, Now);
        Assert.Equal(OrganizationMemberStatus.Removed, member.Status);
        Assert.Equal("OrganizationMember.NotFound", Assert.Throws<DomainException>(() => _organization.ReactivateMember(member.Id, Now)).Code);
    }

    [Fact]
    public void A_suspended_member_can_be_removed()
    {
        var member = Add();
        _organization.SuspendMember(member.Id, Now);

        _organization.RemoveMember(member.Id, Now);

        Assert.Equal(OrganizationMemberStatus.Removed, member.Status);
    }

    [Fact]
    public void The_last_active_owner_cannot_be_suspended_or_removed()
    {
        Assert.Equal("Organization.LastOwner", Assert.Throws<DomainException>(() => _organization.SuspendMember(Owner.Id, Now)).Code);
        Assert.Equal("Organization.LastOwner", Assert.Throws<DomainException>(() => _organization.RemoveMember(Owner.Id, Now)).Code);
        Assert.Equal(OrganizationMemberStatus.Active, Owner.Status);
        Assert.Equal(1, _organization.CountActiveOwners());
    }

    [Fact]
    public void Owner_role_cannot_be_granted_or_removed_directly()
    {
        var member = Add();

        Assert.Equal("OrganizationRole.OwnerRequiresTransfer", Assert.Throws<DomainException>(() => _organization.AssignRole(member.Id, OrganizationRoleCodes.Owner, Owner.UserId, Now)).Code);
        Assert.Equal("OrganizationRole.OwnerRequiresTransfer", Assert.Throws<DomainException>(() => _organization.AddMember(Guid.NewGuid(), [Role(_organization, OrganizationRoleCodes.Owner)], Owner.UserId, Now)).Code);

        _organization.AssignRole(Owner.Id, OrganizationRoleCodes.Admin, Owner.UserId, Now);
        Assert.Equal("OrganizationRole.OwnerRequiresTransfer", Assert.Throws<DomainException>(() => _organization.RemoveRole(Owner.Id, OrganizationRoleCodes.Owner, Now)).Code);
    }

    [Fact]
    public void Role_assignment_is_idempotent_and_a_member_keeps_at_least_one_role()
    {
        var member = Add(OrganizationRoleCodes.Driver);

        Assert.True(_organization.AssignRole(member.Id, OrganizationRoleCodes.Dispatcher, Owner.UserId, Now));
        Assert.False(_organization.AssignRole(member.Id, OrganizationRoleCodes.Dispatcher, Owner.UserId, Now));
        Assert.Equal(2, member.Roles.Count);

        Assert.True(_organization.RemoveRole(member.Id, OrganizationRoleCodes.Driver, Now));
        Assert.False(_organization.RemoveRole(member.Id, OrganizationRoleCodes.Driver, Now));
        Assert.Equal("OrganizationMember.RoleRequired", Assert.Throws<DomainException>(() => _organization.RemoveRole(member.Id, OrganizationRoleCodes.Dispatcher, Now)).Code);
        Assert.Equal([OrganizationRoleCodes.Dispatcher], _organization.RoleCodesOf(member));
    }

    [Fact]
    public void Same_role_can_be_held_by_several_members()
    {
        var first = Add(OrganizationRoleCodes.Driver);
        var second = Add(OrganizationRoleCodes.Driver);

        var driverRole = Role(_organization, OrganizationRoleCodes.Driver);
        Assert.True(first.HasRole(driverRole));
        Assert.True(second.HasRole(driverRole));
    }

    [Fact]
    public void Unknown_roles_and_members_are_rejected()
    {
        Assert.Equal("OrganizationRole.NotFound", Assert.Throws<DomainException>(() => _organization.AddMember(Guid.NewGuid(), [Guid.NewGuid()], Owner.UserId, Now)).Code);
        Assert.Equal("OrganizationMember.RoleRequired", Assert.Throws<DomainException>(() => _organization.AddMember(Guid.NewGuid(), [], Owner.UserId, Now)).Code);
        Assert.Equal("OrganizationMember.NotFound", Assert.Throws<DomainException>(() => _organization.SuspendMember(Guid.NewGuid(), Now)).Code);
        Assert.Equal("OrganizationRole.NotFound", Assert.Throws<DomainException>(() => _organization.AssignRole(Owner.Id, "PILOT", Owner.UserId, Now)).Code);
    }

    [Fact]
    public void Ownership_transfer_moves_owner_and_keeps_previous_owner_as_admin()
    {
        var target = Add(OrganizationRoleCodes.Manager);
        var previousOwner = Owner;

        var newOwner = _organization.TransferOwnership(previousOwner.UserId, target.Id, Now);

        Assert.Same(target, newOwner);
        Assert.Contains(OrganizationRoleCodes.Owner, _organization.RoleCodesOf(target));
        Assert.Contains(OrganizationRoleCodes.Manager, _organization.RoleCodesOf(target));
        Assert.Equal([OrganizationRoleCodes.Admin], _organization.RoleCodesOf(previousOwner));
        Assert.Equal(1, _organization.CountActiveOwners());

        // The previous owner is now an ordinary member and can be removed; the new owner is the last owner.
        _organization.RemoveMember(previousOwner.Id, Now);
        Assert.Equal("Organization.LastOwner", Assert.Throws<DomainException>(() => _organization.RemoveMember(target.Id, Now)).Code);
    }

    [Fact]
    public void Ownership_transfer_requires_an_active_owner_and_an_active_other_target()
    {
        var member = Add();
        var suspended = Add();
        _organization.SuspendMember(suspended.Id, Now);

        Assert.Equal("Organization.NotOwner", Assert.Throws<DomainException>(() => _organization.TransferOwnership(member.UserId, member.Id, Now)).Code);
        Assert.Equal("Organization.TransferToSelf", Assert.Throws<DomainException>(() => _organization.TransferOwnership(Owner.UserId, Owner.Id, Now)).Code);
        Assert.Equal("Organization.TransferTargetNotActive", Assert.Throws<DomainException>(() => _organization.TransferOwnership(Owner.UserId, suspended.Id, Now)).Code);
        Assert.Equal("OrganizationMember.NotFound", Assert.Throws<DomainException>(() => _organization.TransferOwnership(Owner.UserId, Guid.NewGuid(), Now)).Code);
        Assert.Equal([OrganizationRoleCodes.Owner], _organization.RoleCodesOf(Owner));
    }
}
