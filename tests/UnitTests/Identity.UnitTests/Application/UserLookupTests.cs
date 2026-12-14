using Identity.Application.Authentication;
using Identity.Application.Common;
using Identity.Application.Users;
using Identity.Domain.Users;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

/// <summary>The exact user lookup: normalization shared with registration and sign-in, minimal output, no enumeration.</summary>
public sealed class UserLookupTests
{
    private const string Phone = "+84901234567";

    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("Driver.One@Example.com")]
    [InlineData("driver.one@example.com")]
    [InlineData("  DRIVER.ONE@EXAMPLE.COM  ")]
    public async Task Email_is_normalized_like_registration_and_sign_in(string email)
    {
        var (harness, user) = await RegisteredAsync();

        var result = await harness.LookupUser().HandleAsync(email, null, None);

        Assert.True(result.IsSuccess, result.Error?.Code);
        Assert.Equal(new UserLookupDto(user.Id, "Driver One"), result.Value);
    }

    [Theory]
    [InlineData("+84901234567")]
    [InlineData(" +84 901 234 567 ")]
    [InlineData("+84-90-123-4567")]
    [InlineData("(+84) 901.234.567")]
    [InlineData("0084901234567")]
    public async Task Phone_is_normalized_to_E164_like_registration_and_sign_in(string phone)
    {
        var (harness, user) = await RegisteredAsync();

        var result = await harness.LookupUser().HandleAsync(null, phone, None);

        Assert.Equal(user.Id, result.Value.Id);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "  ")]
    [InlineData(IdentityTestHarness.Email, Phone)]
    public async Task Exactly_one_identifier_is_required(string? email, string? phone)
    {
        var (harness, _) = await RegisteredAsync();

        var result = await harness.LookupUser().HandleAsync(email, phone, None);

        Assert.Same(IdentityErrors.LookupIdentifierInvalid, result.Error);
    }

    [Theory]
    [InlineData("not-an-email", null)]
    [InlineData("driver one@example.com", null)]
    [InlineData("driver@localhost", null)]
    [InlineData(null, "0901234567")]
    [InlineData(null, "84901234567")]
    [InlineData(null, "+84 90 ABC 4567")]
    [InlineData(null, "+0123456789")]
    public async Task Invalid_formats_are_rejected_without_a_lookup(string? email, string? phone)
    {
        var (harness, _) = await RegisteredAsync();

        Assert.Same(IdentityErrors.LookupIdentifierInvalid, (await harness.LookupUser().HandleAsync(email, phone, None)).Error);
    }

    [Fact]
    public async Task Identifiers_over_the_maximum_length_are_rejected()
    {
        var (harness, _) = await RegisteredAsync();
        var longEmail = new string('a', EmailAddress.MaxLength - "@example.com".Length + 1) + "@example.com";
        var longPhone = "+84 " + new string('9', 29);

        Assert.Equal(255, longEmail.Length);
        Assert.Same(IdentityErrors.LookupIdentifierInvalid, (await harness.LookupUser().HandleAsync(longEmail, null, None)).Error);
        Assert.Same(IdentityErrors.LookupIdentifierInvalid, (await harness.LookupUser().HandleAsync(null, longPhone, None)).Error);
    }

    [Fact]
    public async Task Unknown_and_suspended_accounts_are_indistinguishable()
    {
        var (harness, user) = await RegisteredAsync();
        var unknown = await harness.LookupUser().HandleAsync("nobody@example.com", null, None);

        user.Suspend(harness.Clock.UtcNow);
        var suspendedByEmail = await harness.LookupUser().HandleAsync(IdentityTestHarness.Email, null, None);
        var suspendedByPhone = await harness.LookupUser().HandleAsync(null, Phone, None);

        Assert.Same(IdentityErrors.UserNotFound, unknown.Error);
        Assert.Same(IdentityErrors.UserNotFound, suspendedByEmail.Error);
        Assert.Same(IdentityErrors.UserNotFound, suspendedByPhone.Error);

        user.Reactivate(harness.Clock.UtcNow);
        Assert.True((await harness.LookupUser().HandleAsync(IdentityTestHarness.Email, null, None)).IsSuccess);
    }

    [Fact]
    public void The_result_carries_only_the_id_and_the_full_name()
    {
        Assert.Equal(["FullName", "Id"], typeof(UserLookupDto).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.False(typeof(UserLookupDto).IsAssignableTo(typeof(UserDto)));
    }

    private static async Task<(IdentityTestHarness Harness, User User)> RegisteredAsync()
    {
        var harness = new IdentityTestHarness();
        var result = await harness.Register().HandleAsync(
            new RegisterCommand(IdentityTestHarness.Email, Phone, IdentityTestHarness.Password, IdentityTestHarness.Password, "Driver One"), None);
        Assert.True(result.IsSuccess, result.Error?.Code);

        // A second account, so a match is never "the only user".
        await harness.Register().HandleAsync(new RegisterCommand("other@example.com", "+84909999999", IdentityTestHarness.Password, IdentityTestHarness.Password, "Other User"), None);
        return (harness, harness.Store.Users.Single(u => u.Id == result.Value.Id));
    }
}
