using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Authentication;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

public sealed class RegisterTests
{
    private readonly IdentityTestHarness _harness = new();

    private Task<Result<Identity.Application.Users.UserDto>> RegisterAsync(string? email, string? phone, string password = IdentityTestHarness.Password, string? confirm = null, string fullName = "Driver One") =>
        _harness.Register().HandleAsync(new RegisterCommand(email, phone, password, confirm ?? password, fullName), CancellationToken.None);

    [Fact]
    public async Task Registers_an_unverified_account_without_roles_and_hashes_the_password()
    {
        var result = await RegisterAsync(" Driver.One@Example.com ", "+84 901 234 567");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value.Roles);
        Assert.Empty(result.Value.Permissions);
        Assert.False(result.Value.EmailVerified);
        Assert.False(result.Value.PhoneVerified);
        Assert.Equal("Active", result.Value.Status);
        Assert.Equal("+84901234567", result.Value.PhoneNumber);

        var user = Assert.Single(_harness.Store.Users);
        Assert.Equal("driver.one@example.com", user.NormalizedEmail);
        Assert.Empty(user.Roles);
        Assert.NotEqual(IdentityTestHarness.Password, user.PasswordHash);
        Assert.StartsWith("$2", user.PasswordHash, StringComparison.Ordinal);
        Assert.True(_harness.Hasher.Verify(IdentityTestHarness.Password, user.PasswordHash));
    }

    [Fact]
    public async Task Phone_only_registration_is_supported()
    {
        var result = await RegisterAsync(null, "0084901234567");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value.Email);
        Assert.Equal("+84901234567", result.Value.PhoneNumber);
    }

    [Theory]
    [InlineData(null, null, "Auth.IdentifierRequired")]
    [InlineData("  ", "", "Auth.IdentifierRequired")]
    [InlineData("not-an-email", null, "Auth.InvalidEmail")]
    [InlineData(null, "0901234567", "Auth.InvalidPhoneNumber")]
    public async Task Invalid_identifiers_are_validation_errors(string? email, string? phone, string code)
    {
        var result = await RegisterAsync(email, phone);

        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Empty(_harness.Store.Users);
    }

    [Theory]
    [InlineData("short1", "Password.TooShort")]
    [InlineData("onlyletters", "Password.MissingLetterOrDigit")]
    [InlineData("1234567890", "Password.MissingLetterOrDigit")]
    public async Task Password_policy_is_enforced(string password, string code)
    {
        var result = await RegisterAsync("a@example.com", null, password);

        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public async Task Password_confirmation_must_match()
    {
        var result = await RegisterAsync("a@example.com", null, confirm: "Different-pass-1");

        Assert.Equal("Auth.PasswordsDoNotMatch", result.Error!.Code);
    }

    [Fact]
    public async Task Blank_full_name_is_rejected()
    {
        var result = await RegisterAsync("a@example.com", null, fullName: "   ");

        Assert.Equal("Auth.InvalidFullName", result.Error!.Code);
    }

    [Theory]
    [InlineData("DRIVER.ONE@example.com", null)]
    [InlineData("other@example.com", "+84901234567")]
    public async Task Duplicate_normalized_identifiers_are_a_conflict(string email, string? phone)
    {
        Assert.True((await RegisterAsync("driver.one@example.com", "+84 90 123 4567")).IsSuccess);

        var result = await RegisterAsync(email, phone);

        Assert.Equal("Auth.IdentifierAlreadyRegistered", result.Error!.Code);
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Single(_harness.Store.Users);
    }

    [Fact]
    public async Task A_concurrent_duplicate_caught_by_the_unique_index_is_a_conflict()
    {
        _harness.Store.PlanSaveOutcome(SaveOutcome.UniqueConstraintViolation);

        var result = await RegisterAsync("race@example.com", null);

        Assert.Equal("Auth.IdentifierAlreadyRegistered", result.Error!.Code);
    }
}
