using Organizations.Application.Abstractions;
using Organizations.Application.Common;
using Organizations.Application.Organizations;
using Organizations.Domain.Audit;
using Organizations.Domain.Roles;
using Organizations.UnitTests.Support;

namespace Organizations.UnitTests.Application;

public sealed class OrganizationUseCaseTests
{
    private readonly OrganizationsTestHarness _harness = new();

    [Fact]
    public async Task Create_makes_the_current_user_the_only_owner_in_one_save()
    {
        var (organization, ownerUserId) = await _harness.CreateOrganizationAsync("  acme-logistics ");

        Assert.Equal("ACME-LOGISTICS", organization.OrganizationCode);
        var owner = Assert.Single(organization.Members);
        Assert.Equal(ownerUserId, owner.UserId);
        Assert.Equal([OrganizationRoleCodes.Owner], organization.RoleCodesOf(owner));
        Assert.Equal(OrganizationRoleCodes.All.Count, organization.Roles.Count);
        Assert.Equal(1, _harness.Store.SaveCount);
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.OrganizationCreated && e.ActorUserId == ownerUserId);
    }

    [Fact]
    public async Task Create_returns_membership_and_permissions_of_the_owner()
    {
        _harness.SignInNewUser();
        var result = await _harness.CreateOrganization().HandleAsync(new CreateOrganizationCommand("SGN-01", "Saigon Freight", "SHIPPER", "0312345678", "Ops@Example.com", "+84901234567"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("SHIPPER", result.Value.OrganizationType);
        Assert.Equal("ACTIVE", result.Value.Status);
        Assert.Equal("ops@example.com", result.Value.Email);
        Assert.Equal([OrganizationRoleCodes.Owner], result.Value.Membership.Roles);
        Assert.Contains(OrganizationPermissions.OwnershipTransfer, result.Value.Membership.Permissions);
    }

    [Theory]
    [InlineData("x", "Name", "SHIPPER", "Organization.CodeInvalid")]
    [InlineData("GOOD-CODE", "N", "SHIPPER", "Organization.NameInvalid")]
    [InlineData("GOOD-CODE", "Name", "AIRLINE", "Organization.TypeInvalid")]
    public async Task Create_rejects_invalid_input(string code, string name, string type, string expectedError)
    {
        _harness.SignInNewUser();
        var result = await _harness.CreateOrganization().HandleAsync(new CreateOrganizationCommand(code, name, type, null, null, null), CancellationToken.None);

        Assert.Equal(expectedError, result.Error?.Code);
        Assert.Empty(_harness.Store.Organizations);
        Assert.Equal(0, _harness.Store.SaveCount);
    }

    [Fact]
    public async Task Create_rejects_a_duplicate_code()
    {
        await _harness.CreateOrganizationAsync("ACME");
        _harness.SignInNewUser();

        var result = await _harness.CreateOrganization().HandleAsync(new CreateOrganizationCommand("acme", "Other", "OTHER", null, null, null), CancellationToken.None);

        Assert.Equal(OrganizationErrors.CodeAlreadyExists, result.Error);
    }

    [Fact]
    public async Task Create_maps_a_concurrent_duplicate_code_to_conflict()
    {
        _harness.SignInNewUser();
        _harness.Store.PlanSaveOutcome(SaveOutcome.UniqueConstraintViolation);

        var result = await _harness.CreateOrganization().HandleAsync(new CreateOrganizationCommand("RACE", "Race", "OTHER", null, null, null), CancellationToken.None);

        Assert.Equal(OrganizationErrors.CodeAlreadyExists, result.Error);
    }

    [Fact]
    public async Task A_user_who_is_not_a_member_gets_not_found_even_with_a_valid_id()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        _harness.SignInNewUser();

        Assert.Equal(OrganizationErrors.NotFound, (await _harness.GetOrganization().HandleAsync(organization.Id, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.NotFound, (await _harness.ListRoles().HandleAsync(organization.Id, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.NotFound, (await _harness.ListMembers().HandleAsync(organization.Id, null, null, null, null, CancellationToken.None)).Error);
        Assert.Equal(OrganizationErrors.NotFound, (await _harness.UpdateOrganization().HandleAsync(new UpdateOrganizationCommand(organization.Id, "Hijacked", "OTHER", null, null, null), CancellationToken.None)).Error);
        Assert.Equal("Acme Logistics", organization.OrganizationName);
    }

    [Fact]
    public async Task A_suspended_or_removed_member_loses_access()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var member = _harness.AddMember(organization, OrganizationRoleCodes.Member);
        organization.SuspendMember(member.Id, _harness.Clock.UtcNow);
        _harness.ActAs(member.UserId);

        Assert.Equal(OrganizationErrors.NotFound, (await _harness.GetOrganization().HandleAsync(organization.Id, CancellationToken.None)).Error);
    }

    [Fact]
    public async Task Update_requires_organization_update_permission()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var manager = _harness.AddMember(organization, OrganizationRoleCodes.Manager);
        var admin = _harness.AddMember(organization, OrganizationRoleCodes.Admin);

        _harness.ActAs(manager.UserId);
        var denied = await _harness.UpdateOrganization().HandleAsync(new UpdateOrganizationCommand(organization.Id, "Renamed", "OTHER", null, null, null), CancellationToken.None);
        Assert.Equal(OrganizationErrors.Forbidden, denied.Error);

        _harness.ActAs(admin.UserId);
        var allowed = await _harness.UpdateOrganization().HandleAsync(new UpdateOrganizationCommand(organization.Id, "Renamed", "OTHER", null, null, null), CancellationToken.None);
        Assert.True(allowed.IsSuccess);
        Assert.Equal("Renamed", organization.OrganizationName);
        Assert.Equal("ACME-LOGISTICS", organization.OrganizationCode);
        Assert.Contains(_harness.Store.AuditEntries, e => e.Action == OrganizationAuditAction.OrganizationUpdated && e.ActorUserId == admin.UserId);
    }

    [Fact]
    public async Task Changes_to_a_suspended_organization_are_rejected_but_reads_are_allowed()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        organization.Suspend(_harness.Clock.UtcNow);

        Assert.True((await _harness.GetOrganization().HandleAsync(organization.Id, CancellationToken.None)).IsSuccess);
        var update = await _harness.UpdateOrganization().HandleAsync(new UpdateOrganizationCommand(organization.Id, "Renamed", "OTHER", null, null, null), CancellationToken.None);
        Assert.Equal(OrganizationErrors.NotActive, update.Error);
        Assert.Equal("Acme Logistics", organization.OrganizationName);
    }

    [Fact]
    public async Task ListMine_returns_only_organizations_with_an_active_membership()
    {
        var (first, ownerUserId) = await _harness.CreateOrganizationAsync("FIRST");
        var second = (await _harness.CreateOrganizationAsync("SECOND")).Organization;
        var membership = second.AddMember(ownerUserId, [second.FindRole(OrganizationRoleCodes.Driver)!.Id], second.CreatedByUserId, _harness.Clock.UtcNow);
        await _harness.CreateOrganizationAsync("THIRD");

        _harness.ActAs(ownerUserId);
        var result = await _harness.ListMyOrganizations().HandleAsync(null, null, null, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.TotalCount);
        Assert.Contains(result.Value.Items, o => o.Id == first.Id && o.Membership.Roles.SequenceEqual([OrganizationRoleCodes.Owner]));
        Assert.Contains(result.Value.Items, o => o.Id == second.Id && o.Membership.MemberId == membership.Id && o.Membership.Roles.SequenceEqual([OrganizationRoleCodes.Driver]));
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task ListMine_validates_paging(int page, int pageSize)
    {
        _harness.SignInNewUser();
        var result = await _harness.ListMyOrganizations().HandleAsync(null, page, pageSize, CancellationToken.None);
        Assert.Equal("Paging.Invalid", result.Error?.Code);
    }

    [Fact]
    public async Task Roles_are_listed_by_rank_with_their_permissions()
    {
        var (organization, _) = await _harness.CreateOrganizationAsync();
        var result = await _harness.ListRoles().HandleAsync(organization.Id, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrganizationRoleCodes.Owner, result.Value[0].Code);
        Assert.All(result.Value, r => Assert.True(r.IsSystemRole));
        Assert.DoesNotContain(OrganizationPermissions.MemberManage, result.Value.Single(r => r.Code == OrganizationRoleCodes.Driver).Permissions);
    }
}
