using Organizations.Application.Common;
using Organizations.Application.Organizations;
using Organizations.Domain.Organizations;
using Organizations.UnitTests.Support;

namespace Organizations.UnitTests.Application;

/// <summary>The organization directory search: active organizations only, code prefix or name fragment, minimal output.</summary>
public sealed class OrganizationDirectoryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("  a  ")]
    public async Task Search_shorter_than_two_characters_after_trimming_is_invalid(string? search)
    {
        var harness = await DirectoryAsync();

        Assert.Same(OrganizationErrors.DirectorySearchInvalid, (await harness.SearchDirectory().HandleAsync(search, null, null, null, None)).Error);
    }

    [Fact]
    public async Task Search_of_100_characters_is_accepted_and_101_is_invalid()
    {
        var harness = await DirectoryAsync();

        Assert.True((await harness.SearchDirectory().HandleAsync(new string('x', 100), null, null, null, None)).IsSuccess);
        Assert.True((await harness.SearchDirectory().HandleAsync("  " + new string('x', 100) + "  ", null, null, null, None)).IsSuccess);
        Assert.Same(OrganizationErrors.DirectorySearchInvalid, (await harness.SearchDirectory().HandleAsync(new string('x', 101), null, null, null, None)).Error);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("ABC")]
    [InlineData("  aBc-0  ")]
    public async Task Code_prefix_matches_ignoring_case_and_surrounding_whitespace(string search)
    {
        var harness = await DirectoryAsync();

        var codes = await CodesAsync(harness, search);

        Assert.Equal(["ABC-001", "ABC-002"], codes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Code_matches_only_as_a_prefix()
    {
        var harness = await DirectoryAsync();

        // "001" is inside "ABC-001" and "XYZ-001" but starts no code, and no name contains it.
        Assert.Empty(await CodesAsync(harness, "001"));
    }

    [Theory]
    [InlineData("transport")]
    [InlineData("TRANSPORT")]
    [InlineData("nsPor")]
    public async Task Name_fragment_matches_anywhere_ignoring_case(string search)
    {
        var harness = await DirectoryAsync();

        Assert.Equal(["ABC-001", "XYZ-001"], (await CodesAsync(harness, search)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Type_filter_is_optional_and_validated()
    {
        var harness = await DirectoryAsync();

        Assert.Equal(["ABC-001", "XYZ-001"], (await CodesAsync(harness, "ex", "transport_company")).Order(StringComparer.Ordinal));
        Assert.Equal(["ABC-002"], await CodesAsync(harness, "abc", "SHIPPER"));
        Assert.Same(OrganizationErrors.TypeInvalid, (await harness.SearchDirectory().HandleAsync("abc", "CARRIER", null, null, None)).Error);
    }

    [Fact]
    public async Task Only_active_organizations_are_listed()
    {
        var harness = await DirectoryAsync();
        Assert.Equal(4, (await harness.SearchDirectory().HandleAsync("ex", null, null, null, None)).Value.TotalCount);

        ByCode("ABC-001").Suspend(harness.Clock.UtcNow);
        ByCode("XYZ-001").Close(harness.Clock.UtcNow);

        Assert.Equal(["ABC-002"], await CodesAsync(harness, "abc"));
        Assert.Empty(await CodesAsync(harness, "xyz"));
        Assert.Equal(2, (await harness.SearchDirectory().HandleAsync("ex", null, null, null, None)).Value.TotalCount);

        Organization ByCode(string code) => harness.Store.Organizations.Single(o => o.OrganizationCode == code);
    }

    [Fact]
    public async Task The_caller_needs_no_membership()
    {
        var harness = await DirectoryAsync();
        harness.SignInNewUser();

        Assert.Equal(["ABC-001", "ABC-002"], (await CodesAsync(harness, "abc")).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Paging_defaults_to_twenty_and_is_capped_at_twenty()
    {
        var harness = new OrganizationsTestHarness();
        for (var i = 0; i < 25; i++)
        {
            await CreateAsync(harness, $"BULK-{i:00}", $"Bulk {i:00}", "OTHER");
        }

        var first = (await harness.SearchDirectory().HandleAsync("bulk", null, null, null, None)).Value;
        Assert.Equal((1, 20, 25, 2, 20), (first.Page, first.PageSize, first.TotalCount, first.TotalPages, first.Items.Count));

        var second = (await harness.SearchDirectory().HandleAsync("bulk", null, 2, 20, None)).Value;
        Assert.Equal(["BULK-20", "BULK-21", "BULK-22", "BULK-23", "BULK-24"], second.Items.Select(o => o.OrganizationCode));

        foreach (var (page, pageSize) in new (int?, int?)[] { (null, 21), (null, 100), (null, 0), (0, null), (-1, 5) })
        {
            var invalid = (await harness.SearchDirectory().HandleAsync("bulk", null, page, pageSize, None)).Error;
            Assert.Equal("Paging.Invalid", invalid?.Code);
        }

        Assert.Contains("between 1 and 20", (await harness.SearchDirectory().HandleAsync("bulk", null, null, 21, None)).Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Results_are_sorted_by_name_then_id()
    {
        var harness = new OrganizationsTestHarness();
        var zeta = await CreateAsync(harness, "SORT-3", "Zeta Freight", "OTHER");
        var alphaOne = await CreateAsync(harness, "SORT-1", "Alpha Freight", "OTHER");
        var alphaTwo = await CreateAsync(harness, "SORT-2", "Alpha Freight", "OTHER");

        var items = (await harness.SearchDirectory().HandleAsync("sort", null, null, null, None)).Value.Items;

        Assert.Equal([.. new[] { alphaOne, alphaTwo }.Order(), zeta], items.Select(o => o.Id));
    }

    [Fact]
    public async Task Results_expose_only_identity_and_type()
    {
        var harness = new OrganizationsTestHarness();
        var id = await CreateAsync(harness, "PRIV-1", "Private Details Co", "TRANSPORT_COMPANY", taxCode: "0312345678", email: "ops@private.example", phone: "+84901112233");

        var item = Assert.Single((await harness.SearchDirectory().HandleAsync("priv", null, null, null, None)).Value.Items);

        Assert.Equal(new OrganizationLookupDto(id, "PRIV-1", "Private Details Co", "TRANSPORT_COMPANY"), item);
        Assert.Equal(["Id", "OrganizationCode", "OrganizationName", "OrganizationType"], typeof(OrganizationLookupDto).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>Four active organizations of three types; every name contains "Ex", no name contains a code.</summary>
    private static async Task<OrganizationsTestHarness> DirectoryAsync()
    {
        var harness = new OrganizationsTestHarness();
        await CreateAsync(harness, "ABC-001", "ABC Transport Express", "TRANSPORT_COMPANY");
        await CreateAsync(harness, "ABC-002", "ABC Shipping Express", "SHIPPER");
        await CreateAsync(harness, "XYZ-001", "XYZ Transport Express", "TRANSPORT_COMPANY");
        await CreateAsync(harness, "WARE-01", "Northern Warehouse Ex", "WAREHOUSE_OPERATOR");
        return harness;
    }

    private static async Task<Guid> CreateAsync(OrganizationsTestHarness harness, string code, string name, string type, string? taxCode = null, string? email = null, string? phone = null)
    {
        harness.SignInNewUser();
        var result = await harness.CreateOrganization().HandleAsync(new CreateOrganizationCommand(code, name, type, taxCode, email, phone), None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value.Id;
    }

    private static async Task<List<string>> CodesAsync(OrganizationsTestHarness harness, string search, string? type = null)
    {
        var result = await harness.SearchDirectory().HandleAsync(search, type, null, null, None);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return [.. result.Value.Items.Select(o => o.OrganizationCode)];
    }
}
