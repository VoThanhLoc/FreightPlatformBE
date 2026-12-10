using BuildingBlocks.Domain;
using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Application.Members;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;
using Organizations.UnitTests.Support;

namespace Organizations.UnitTests.Application;

public sealed class MemberUseCaseTests
{
    private readonly OrganizationsTestHarness _harness = new();

    [Fact]
    public async Task Members_with_member_read_can_list_members_with_names()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var dispatcher = _harness.AddMember(organization, OrganizationRoleCodes.Dispatcher);
        _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.ActAs(dispatcher.UserId);

        var result = await _harness.ListMembers().HandleAsync(organization.Id, null, null, null, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.TotalCount);
        Assert.Contains(result.Value.Items, m => m.FullName == "Owner One" && m.Roles.SequenceEqual([OrganizationRoleCodes.Owner]));
    }

    [Fact]
    public async Task Members_can_be_filtered_by_role_and_status()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        organization.RemoveMember(driver.Id, _harness.Clock.UtcNow);
        _harness.ActAs(organization.CreatedByUserId);

        var drivers = await _harness.ListMembers().HandleAsync(organization.Id, null, "driver", null, null, CancellationToken.None);
        var removed = await _harness.ListMembers().HandleAsync(organization.Id, "REMOVED", null, null, null, CancellationToken.None);
        var invalid = await _harness.ListMembers().HandleAsync(organization.Id, "BANNED", null, null, null, CancellationToken.None);

        Assert.Equal(1, drivers.Value.TotalCount);
        Assert.Equal(driver.Id, Assert.Single(removed.Value.Items).Id);
        Assert.Equal(OrganizationErrors.MemberStatusInvalid, invalid.Error);
    }

    [Fact]
    public async Task A_driver_cannot_list_members_but_can_read_their_own_membership()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        var other = _harness.AddMember(organization, OrganizationRoleCodes.Member);
        _harness.ActAs(driver.UserId);

        Assert.Equal(OrganizationErrors.Forbidden, (await _harness.ListMembers().HandleAsync(organization.Id, null, null, null, null, CancellationToken.None)).Error);
        Assert.True((await _harness.GetMember().HandleAsync(organization.Id, driver.Id, CancellationToken.None)).IsSuccess);
        Assert.Equal(OrganizationErrors.Forbidden, (await _harness.GetMember().HandleAsync(organization.Id, other.Id, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task A_member_id_from_another_organization_is_not_found()
    {
        var (first, firstOwner) = await _harness.CreateOrganizationAsync("FIRST");
        var (second, _) = await _harness.CreateOrganizationAsync("SECOND");
        var foreignMember = _harness.AddMember(second, OrganizationRoleCodes.Member);
        _harness.ActAs(firstOwner);

        Assert.Equal(OrganizationErrors.MemberNotFound, (await _harness.GetMember().HandleAsync(first.Id, foreignMember.Id, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.MemberNotFound, (await _harness.ChangeMemberStatus().HandleAsync(first.Id, foreignMember.Id, MemberStatusChange.Remove, CancellationToken.None)).Error);
        Assert.True(foreignMember.IsActive);
    }

    [Fact]
    public async Task An_admin_suspends_reactivates_and_removes_a_lower_ranked_member_with_audit()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.ActAs(admin.UserId);
        var handler = _harness.ChangeMemberStatus();

        Assert.Equal("SUSPENDED", (await handler.HandleAsync(organization.Id, driver.Id, MemberStatusChange.Suspend, CancellationToken.None)).Value.Status);
        Assert.Equal("ACTIVE", (await handler.HandleAsync(organization.Id, driver.Id, MemberStatusChange.Reactivate, CancellationToken.None)).Value.Status);
        var removed = await handler.HandleAsync(organization.Id, driver.Id, MemberStatusChange.Remove, CancellationToken.None);

        Assert.Equal("REMOVED", removed.Value.Status);
        Assert.NotNull(removed.Value.LeftAt);
        Assert.Contains(organization.Members, m => m.Id == driver.Id);
        Assert.Equal(
            [OrganizationAuditAction.MemberSuspended, OrganizationAuditAction.MemberReactivated, OrganizationAuditAction.MemberRemoved],
            _harness.Store.AuditEntries.Where(e => e.TargetUserId == driver.UserId).Select(e => e.Action));
    }

    [Fact]
    public async Task An_admin_cannot_manage_the_owner_another_admin_or_themselves()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var owner = organization.Members.Single();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        var otherAdmin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        _harness.ActAs(admin.UserId);
        var handler = _harness.ChangeMemberStatus();

        Assert.Equal(OrganizationErrors.MemberNotManageable, (await handler.HandleAsync(organization.Id, owner.Id, MemberStatusChange.Suspend, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.MemberNotManageable, (await handler.HandleAsync(organization.Id, otherAdmin.Id, MemberStatusChange.Remove, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.CannotManageSelf, (await handler.HandleAsync(organization.Id, admin.Id, MemberStatusChange.Remove, CancellationToken.None)).Error);
        Assert.Equal(1, _harness.Store.SaveCount); // only the creation was saved
    }

    [Fact]
    public async Task A_manager_cannot_suspend_members()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.ActAs(manager.UserId);

        var result = await _harness.ChangeMemberStatus().HandleAsync(organization.Id, driver.Id, MemberStatusChange.Suspend, CancellationToken.None);

        Assert.Equal(OrganizationErrors.Forbidden, result.Error);
        Assert.True(driver.IsActive);
    }

    [Fact]
    public async Task The_owner_cannot_remove_themselves_so_the_last_owner_is_kept()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var owner = organization.Members.Single();
        _harness.ActAs(ownerUserId);

        var result = await _harness.ChangeMemberStatus().HandleAsync(organization.Id, owner.Id, MemberStatusChange.Remove, CancellationToken.None);

        Assert.Equal(OrganizationErrors.CannotManageSelf, result.Error);
        Assert.Equal(1, organization.CountActiveOwners());
    }

    [Fact]
    public async Task An_admin_grants_only_roles_below_their_own()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        _harness.ActAs(admin.UserId);
        var handler = _harness.MemberRoles();

        var granted = await handler.AssignAsync(organization.Id, driver.Id, "dispatcher", CancellationToken.None);
        Assert.True(granted.IsSuccess);
        Assert.Contains(OrganizationRoleCodes.Dispatcher, granted.Value.Roles);

        Assert.Equal(OrganizationErrors.RoleNotGrantable, (await handler.AssignAsync(organization.Id, driver.Id, OrganizationRoleCodes.Admin, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.RoleNotGrantable, (await handler.AssignAsync(organization.Id, driver.Id, OrganizationRoleCodes.Owner, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.RoleUnknown, (await handler.AssignAsync(organization.Id, driver.Id, "SUPERUSER", CancellationToken.None)).Error);
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.RoleAssigned && e.Details == OrganizationRoleCodes.Dispatcher);
    }

    [Fact]
    public async Task An_ordinary_member_cannot_assign_roles_to_anyone_including_themselves()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        var driver = _harness.AddMember(organization, OrganizationRoleCodes.Driver);
        var handler = _harness.MemberRoles();

        _harness.ActAs(manager.UserId);
        Assert.Equal(OrganizationErrors.Forbidden, (await handler.AssignAsync(organization.Id, driver.Id, OrganizationRoleCodes.Member, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.Forbidden, (await handler.AssignAsync(organization.Id, manager.Id, OrganizationRoleCodes.Admin, CancellationToken.None)).Error);

        _harness.ActAs(driver.UserId);
        Assert.Equal(OrganizationErrors.Forbidden, (await handler.AssignAsync(organization.Id, driver.Id, OrganizationRoleCodes.Admin, CancellationToken.None)).Error);
        Assert.Equal([OrganizationRoleCodes.Driver], organization.RoleCodesOf(driver));
    }

    [Fact]
    public async Task An_admin_cannot_promote_themselves()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        _harness.ActAs(admin.UserId);

        var result = await _harness.MemberRoles().AssignAsync(organization.Id, admin.Id, OrganizationRoleCodes.Owner, CancellationToken.None);

        Assert.Equal(OrganizationErrors.CannotManageSelf, result.Error);
    }

    [Fact]
    public async Task Removing_a_role_is_audited_and_repeating_an_assignment_does_not_save()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Member, OrganizationRoleCodes.Accountant);
        _harness.ActAs(ownerUserId);
        var handler = _harness.MemberRoles();
        var savesBefore = _harness.Store.SaveCount;

        Assert.True((await handler.AssignAsync(organization.Id, member.Id, OrganizationRoleCodes.Member, CancellationToken.None)).IsSuccess);
        Assert.Equal(savesBefore, _harness.Store.SaveCount);

        var removed = await handler.RemoveAsync(organization.Id, member.Id, OrganizationRoleCodes.Accountant, CancellationToken.None);
        Assert.Equal([OrganizationRoleCodes.Member], removed.Value.Roles);
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.RoleRemoved);
    }

    [Fact]
    public async Task Removing_the_last_role_of_a_member_is_rejected_by_the_domain()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Member);
        _harness.ActAs(ownerUserId);

        await Assert.ThrowsAsync<DomainException>(() => _harness.MemberRoles().RemoveAsync(organization.Id, member.Id, OrganizationRoleCodes.Member, CancellationToken.None));
    }

    [Fact]
    public async Task Ownership_transfer_swaps_owner_and_keeps_exactly_one_owner()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var previousOwner = organization.Members.Single();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        _harness.ActAs(ownerUserId);

        var result = await _harness.TransferOwnership().HandleAsync(organization.Id, admin.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Contains(OrganizationRoleCodes.Owner, result.Value.Roles);
        Assert.Equal([OrganizationRoleCodes.Admin], organization.RoleCodesOf(previousOwner));
        Assert.Equal(1, organization.CountActiveOwners());
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.OwnershipTransferred && e.TargetUserId == admin.UserId);
    }

    [Fact]
    public async Task Only_the_owner_can_transfer_ownership()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        _harness.ActAs(admin.UserId);

        var result = await _harness.TransferOwnership().HandleAsync(organization.Id, manager.Id, CancellationToken.None);

        Assert.Equal(OrganizationErrors.Forbidden, result.Error);
        Assert.Equal(organization.CreatedByUserId, organization.Members.Single(m => organization.RoleCodesOf(m).Contains(OrganizationRoleCodes.Owner)).UserId);
    }

    [Fact]
    public async Task Ownership_cannot_go_to_a_suspended_member()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Member);
        organization.SuspendMember(member.Id, _harness.Clock.UtcNow);
        _harness.ActAs(ownerUserId);

        var exception = await Assert.ThrowsAsync<DomainException>(() => _harness.TransferOwnership().HandleAsync(organization.Id, member.Id, CancellationToken.None));
        Assert.Equal("Organization.TransferTargetNotActive", exception.Code);
    }

    [Fact]
    public async Task A_concurrent_change_is_reported_as_a_conflict()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Member);
        _harness.ActAs(ownerUserId);
        _harness.Store.PlanSaveOutcome(SaveOutcome.ConcurrencyConflict);

        var result = await _harness.ChangeMemberStatus().HandleAsync(organization.Id, member.Id, MemberStatusChange.Suspend, CancellationToken.None);

        Assert.Equal(OrganizationErrors.ConcurrentModification, result.Error);
    }
}
