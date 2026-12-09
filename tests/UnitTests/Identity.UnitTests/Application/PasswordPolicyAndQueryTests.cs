using Identity.Application.Common;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

public sealed class PasswordPolicyAndQueryTests
{
    [Theory]
    [InlineData("Abcdefg1", null)]
    [InlineData("Abcdefg", "Password.TooShort")]
    [InlineData("abcdefgh", "Password.MissingLetterOrDigit")]
    [InlineData("12345678", "Password.MissingLetterOrDigit")]
    public void Password_rules(string password, string? expectedCode) =>
        Assert.Equal(expectedCode, PasswordPolicy.Validate(password)?.Code);

    [Fact]
    public void Password_longer_than_bcrypt_input_limit_is_rejected()
    {
        // 41 characters (under 64) but 81 UTF-8 bytes: over BCrypt's 72-byte input limit.
        var password = new string('é', 40) + "1";

        Assert.Equal("Password.TooLong", PasswordPolicy.Validate(password)?.Code);
    }

    [Fact]
    public void Password_equal_to_the_identifier_is_rejected() =>
        Assert.Equal("Password.SameAsIdentifier", PasswordPolicy.Validate("User1@example.com", "user1@example.com")?.Code);

    [Fact]
    public async Task Get_user_returns_roles_and_permissions_and_no_secrets()
    {
        var harness = new IdentityTestHarness();
        var user = await harness.RegisterUserAsync();
        harness.Store.RoleCodes[user.Id] = ["PLATFORM_ADMIN"];
        harness.Store.PermissionsByRole["PLATFORM_ADMIN"] = ["IDENTITY.USER.READ"];

        var result = await harness.GetUser().HandleAsync(user.Id, CancellationToken.None);

        Assert.Equal(["PLATFORM_ADMIN"], result.Value.Roles);
        Assert.Equal(["IDENTITY.USER.READ"], result.Value.Permissions);
        Assert.DoesNotContain(typeof(Identity.Application.Users.UserDto).GetProperties(), p => p.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Password", StringComparison.OrdinalIgnoreCase));
        Assert.True(await harness.Permissions().HasPermissionAsync(user.Id, "IDENTITY.USER.READ", CancellationToken.None));
        Assert.False(await harness.Permissions().HasPermissionAsync(user.Id, "IDENTITY.ROLE.MANAGE", CancellationToken.None));
    }

    [Fact]
    public async Task Get_unknown_user_is_not_found()
    {
        var result = await new IdentityTestHarness().GetUser().HandleAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Same(IdentityErrors.UserNotFound, result.Error);
    }
}
