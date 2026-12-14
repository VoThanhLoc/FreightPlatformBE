using BuildingBlocks.Contracts;
using Drivers.Application.Affiliations;
using Drivers.UnitTests.Support;
using Organizations.Contracts;

namespace Drivers.UnitTests.Application;

/// <summary>
/// <c>IDriverAffiliationAuthorization</c>, which scopes the user lookup for affiliations: it must answer exactly as creating
/// an affiliation authorizes (same allowed callers, same 404 / 403 / 422 denials).
/// </summary>
public sealed class AffiliationManagementAuthorizationTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    public static TheoryData<string, ResourceAccessOutcome, string?> Scenarios() => new()
    {
        { OrganizationRoleCodes.Owner, ResourceAccessOutcome.Allowed, null },
        { OrganizationRoleCodes.Admin, ResourceAccessOutcome.Allowed, null },
        { OrganizationRoleCodes.Manager, ResourceAccessOutcome.Forbidden, "Organization.Forbidden" },
        { OrganizationRoleCodes.Dispatcher, ResourceAccessOutcome.Forbidden, "Organization.Forbidden" },
        { OrganizationRoleCodes.Accountant, ResourceAccessOutcome.Forbidden, "Organization.Forbidden" },
        { OrganizationRoleCodes.Driver, ResourceAccessOutcome.Forbidden, "Organization.Forbidden" },
        { OrganizationRoleCodes.Member, ResourceAccessOutcome.Forbidden, "Organization.Forbidden" },
        { "SUSPENDED-OWNER", ResourceAccessOutcome.Rejected, "Organization.NotActive" },
        { "CLOSED-ADMIN", ResourceAccessOutcome.Rejected, "Organization.NotActive" },
        { "NON-MEMBER", ResourceAccessOutcome.NotFound, "Organization.NotFound" },
        { "UNKNOWN-ORGANIZATION", ResourceAccessOutcome.NotFound, "Organization.NotFound" },
    };

    [Theory]
    [MemberData(nameof(Scenarios))]
    public async Task Answers_like_affiliation_creation(string scenario, ResourceAccessOutcome expected, string? expectedCode)
    {
        var harness = new DriversTestHarness();
        var organization = harness.NewOrganization();
        switch (scenario)
        {
            case "SUSPENDED-OWNER":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Suspended);
                break;
            case "CLOSED-ADMIN":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Admin));
                harness.SetOrganizationStatus(organization, OrganizationStatusCodes.Closed);
                break;
            case "NON-MEMBER":
                harness.SignIn(harness.NewMember(harness.NewOrganization(), OrganizationRoleCodes.Owner));
                break;
            case "UNKNOWN-ORGANIZATION":
                harness.SignIn(harness.NewMember(organization, OrganizationRoleCodes.Owner));
                organization = Guid.CreateVersion7();
                break;
            default:
                harness.SignIn(harness.NewMember(organization, scenario));
                break;
        }

        var access = await harness.AffiliationAuthorization().AuthorizeAffiliationManagementAsync(organization, None);

        Assert.Equal(expected, access.Outcome);
        Assert.Equal(expectedCode, access.ErrorCode);

        // Parity with the create use case, whose first check is this one. An allowed caller then meets the driver rules.
        var driver = await harness.NewDriverAsync();
        var created = await harness.Affiliations().CreateAsync(new CreateAffiliationCommand(organization, driver.UserId, "EMPLOYEE", null), None);
        Assert.Equal(expectedCode ?? "Affiliation.RequiresDriverMember", created.Error?.Code);
    }
}
