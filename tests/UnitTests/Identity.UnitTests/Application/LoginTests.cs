using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Application.Results;
using Identity.Application.Authentication;
using Identity.Application.Common;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

public sealed class LoginTests
{
    private readonly IdentityTestHarness _harness = new();

    private Task<Result<AuthTokensDto>> LoginAsync(string identifier, string password) =>
        _harness.Login().HandleAsync(new LoginCommand(identifier, password, "Pixel 9", "device-1", _harness.Client), CancellationToken.None);

    [Fact]
    public async Task Successful_login_issues_tokens_and_persists_only_the_refresh_token_hash()
    {
        var user = await _harness.RegisterUserAsync();

        var result = await LoginAsync("  DRIVER.ONE@example.com ", IdentityTestHarness.Password);

        Assert.True(result.IsSuccess);
        var tokens = result.Value;
        Assert.Equal("Bearer", tokens.TokenType);
        Assert.Equal(user.Id, tokens.User.Id);
        Assert.Equal(_harness.Clock.UtcNow, user.LastLoginAt);

        var session = Assert.Single(_harness.Store.Sessions);
        Assert.Equal(tokens.SessionId, session.Id);
        Assert.Equal("Pixel 9", session.DeviceName);
        Assert.Equal(_harness.Client.IpAddress, session.IpAddress);
        var stored = Assert.Single(session.RefreshTokens);
        Assert.Equal(SHA256.HashData(Encoding.ASCII.GetBytes(tokens.RefreshToken)), stored.TokenHash);
        Assert.Equal((user.Id, session.Id), (_harness.AccessTokens.Issued.Single().UserId, _harness.AccessTokens.Issued.Single().SessionId));
    }

    [Fact]
    public async Task Login_by_phone_number_works()
    {
        await _harness.Register().HandleAsync(new RegisterCommand(null, "+84901234567", IdentityTestHarness.Password, IdentityTestHarness.Password, "Phone User"), CancellationToken.None);

        var result = await LoginAsync("+84 901 234 567", IdentityTestHarness.Password);

        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData("nobody@example.com")]
    [InlineData("not an identifier")]
    [InlineData("")]
    public async Task Unknown_or_malformed_identifier_gets_the_generic_error(string identifier)
    {
        await _harness.RegisterUserAsync();

        var result = await LoginAsync(identifier, IdentityTestHarness.Password);

        Assert.Same(IdentityErrors.InvalidCredentials, result.Error);
        Assert.Empty(_harness.Store.Sessions);
    }

    [Fact]
    public async Task Wrong_password_gets_the_same_generic_error_and_counts_the_failure()
    {
        var user = await _harness.RegisterUserAsync();

        var result = await LoginAsync(IdentityTestHarness.Email, "Wrong-password-1");

        Assert.Same(IdentityErrors.InvalidCredentials, result.Error);
        Assert.Equal(ErrorType.Unauthorized, result.Error!.Type);
        Assert.Equal(1, user.FailedLoginAttempts);
        Assert.Empty(_harness.Store.Sessions);
    }

    [Fact]
    public async Task Account_is_locked_after_repeated_failures_even_for_the_correct_password_until_lockout_ends()
    {
        var user = await _harness.RegisterUserAsync();
        for (var i = 0; i < _harness.Policy.MaxFailedLoginAttempts; i++)
        {
            await LoginAsync(IdentityTestHarness.Email, "Wrong-password-1");
        }

        Assert.True(user.IsLockedOut(_harness.Clock.UtcNow));
        var whileLocked = await LoginAsync(IdentityTestHarness.Email, IdentityTestHarness.Password);
        Assert.Same(IdentityErrors.InvalidCredentials, whileLocked.Error); // indistinguishable from a wrong password
        Assert.Empty(_harness.Store.Sessions);

        _harness.Clock.Advance(_harness.Policy.LockoutDuration);
        var afterLockout = await LoginAsync(IdentityTestHarness.Email, IdentityTestHarness.Password);
        Assert.True(afterLockout.IsSuccess);
        Assert.Equal(0, user.FailedLoginAttempts);
    }

    [Fact]
    public async Task Suspended_account_is_refused_only_after_the_password_is_proven()
    {
        var user = await _harness.RegisterUserAsync();
        user.Suspend(_harness.Clock.UtcNow);

        var wrongPassword = await LoginAsync(IdentityTestHarness.Email, "Wrong-password-1");
        var rightPassword = await LoginAsync(IdentityTestHarness.Email, IdentityTestHarness.Password);

        Assert.Same(IdentityErrors.InvalidCredentials, wrongPassword.Error);
        Assert.Same(IdentityErrors.AccountSuspended, rightPassword.Error);
        Assert.Equal(ErrorType.Forbidden, rightPassword.Error!.Type);
        Assert.Empty(_harness.Store.Sessions);
    }

    [Fact]
    public async Task Each_login_creates_a_separate_session()
    {
        await _harness.RegisterUserAsync();

        var first = await _harness.LoginAsync();
        var second = await _harness.LoginAsync();

        Assert.NotEqual(first.SessionId, second.SessionId);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(2, _harness.Store.Sessions.Count);
    }

    [Fact]
    public async Task Assigned_global_roles_are_passed_to_the_access_token()
    {
        var user = await _harness.RegisterUserAsync();
        _harness.Store.RoleCodes[user.Id] = ["PLATFORM_ADMIN"];
        _harness.Store.PermissionsByRole["PLATFORM_ADMIN"] = ["IDENTITY.USER.READ"];

        var tokens = await _harness.LoginAsync();

        Assert.Equal(["PLATFORM_ADMIN"], _harness.AccessTokens.Issued.Single().Roles);
        Assert.Equal(["IDENTITY.USER.READ"], tokens.User.Permissions);
    }
}
