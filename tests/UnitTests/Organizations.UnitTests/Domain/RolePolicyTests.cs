using Organizations.Domain.Roles;
using static Organizations.Domain.Roles.OrganizationPermissions;
using static Organizations.Domain.Roles.OrganizationRoleCodes;

namespace Organizations.UnitTests.Domain;

/// <summary>The documented authorization matrix (docs/business/organizations.md), asserted cell by cell.</summary>
public sealed class RolePolicyTests
{
    public static TheoryData<string, string, bool> MatrixCells()
    {
        // Expected matrix: rows are permissions, columns are OWNER, ADMIN, MANAGER, DISPATCHER, ACCOUNTANT, DRIVER, MEMBER.
        var expected = new Dictionary<string, bool[]>
        {
            [OrganizationRead] = [true, true, true, true, true, true, true],
            [OrganizationUpdate] = [true, true, false, false, false, false, false],
            [MemberRead] = [true, true, true, true, false, false, false],
            [MemberManage] = [true, true, false, false, false, false, false],
            [RoleAssign] = [true, true, false, false, false, false, false],
            [OwnershipTransfer] = [true, false, false, false, false, false, false],
            [InvitationRead] = [true, true, true, false, false, false, false],
            [InvitationManage] = [true, true, true, false, false, false, false],
            [DocumentRead] = [true, true, true, false, true, false, false],
            [DocumentManage] = [true, true, false, false, false, false, false],
            [AddressRead] = [true, true, true, true, true, true, true],
            [AddressManage] = [true, true, true, false, false, false, false],
        };

        var data = new TheoryData<string, string, bool>();
        foreach (var (permission, allowed) in expected)
        {
            for (var i = 0; i < All.Count; i++)
            {
                data.Add(All[i], permission, allowed[i]);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(MatrixCells))]
    public void Matrix_cell(string role, string permission, bool allowed) =>
        Assert.Equal(allowed, OrganizationRolePolicy.HasPermission([role], permission));

    [Fact]
    public void Every_default_role_has_a_rank_and_a_permission_set()
    {
        Assert.Equal(All.Order(), OrganizationRolePolicy.Ranks.Keys.Order());
        Assert.Equal(All.Order(), OrganizationRolePolicy.Matrix.Keys.Order());
    }

    [Fact]
    public void Permissions_are_the_union_of_the_roles()
    {
        var permissions = OrganizationRolePolicy.PermissionsOf([Dispatcher, Accountant]);

        Assert.Contains(MemberRead, permissions);
        Assert.Contains(DocumentRead, permissions);
        Assert.DoesNotContain(MemberManage, permissions);
        Assert.False(OrganizationRolePolicy.HasPermission([], OrganizationRead));
        Assert.False(OrganizationRolePolicy.HasPermission(["UNKNOWN"], OrganizationRead));
    }

    [Theory]
    [InlineData(Owner, Admin, true)]
    [InlineData(Owner, Member, true)]
    [InlineData(Owner, Owner, false)]
    [InlineData(Admin, Manager, true)]
    [InlineData(Admin, Driver, true)]
    [InlineData(Admin, Admin, false)]
    [InlineData(Admin, Owner, false)]
    [InlineData(Manager, Dispatcher, true)]
    [InlineData(Manager, Member, true)]
    [InlineData(Manager, Manager, false)]
    [InlineData(Manager, Admin, false)]
    [InlineData(Dispatcher, Driver, true)]
    [InlineData(Dispatcher, Accountant, false)]
    [InlineData(Member, Member, false)]
    [InlineData(Driver, Member, false)]
    public void Roles_can_only_be_granted_below_the_actors_rank(string actorRole, string role, bool allowed) =>
        Assert.Equal(allowed, OrganizationRolePolicy.CanGrant([actorRole], role));

    [Fact]
    public void Unknown_roles_cannot_be_granted() => Assert.False(OrganizationRolePolicy.CanGrant([Owner], "SUPERUSER"));

    [Theory]
    [InlineData(new[] { Owner }, new[] { Admin }, true)]
    [InlineData(new[] { Admin }, new[] { Admin }, false)]
    [InlineData(new[] { Admin }, new[] { Owner }, false)]
    [InlineData(new[] { Admin }, new[] { Manager, Driver }, true)]
    [InlineData(new[] { Manager }, new[] { Driver }, true)]
    [InlineData(new[] { Driver, Manager }, new[] { Admin, Member }, false)]
    [InlineData(new[] { Member }, new[] { Driver }, false)]
    public void Members_can_only_be_managed_by_higher_rank(string[] actor, string[] target, bool allowed) =>
        Assert.Equal(allowed, OrganizationRolePolicy.CanManage(actor, target));

    [Fact]
    public void Rank_is_the_highest_role()
    {
        Assert.Equal(80, OrganizationRolePolicy.RankOf([Member, Admin, Driver]));
        Assert.Equal(0, OrganizationRolePolicy.RankOf([]));
    }
}
