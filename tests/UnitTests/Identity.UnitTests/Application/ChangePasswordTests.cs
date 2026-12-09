using Identity.Application.Authentication;
using Identity.Application.Common;
using Identity.Domain.Sessions;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

public sealed class ChangePasswordTests
{
    private const string NewPassword = "Brand-new-pass-7";
    private readonly IdentityTestHarness _harness = new();

    private Task<BuildingBlocks.Application.Results.Result> ChangeAsync(Guid userId, string current, string next, string? confirm = null) =>
        _harness.ChangePassword().HandleAsync(new ChangePasswordCommand(userId, current, next, confirm ?? next, _harness.Client), CancellationToken.None);

    [Fact]
    public async Task Changing_the_password_revokes_all_sessions_and_only_the_new_password_works()
    {
        var user = await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        await _harness.LoginAsync();

        var result = await ChangeAsync(user.Id, IdentityTestHarness.Password, NewPassword);

        Assert.True(result.IsSuccess);
        Assert.All(_harness.Store.Sessions, s => Assert.Equal(RevocationReason.PasswordChanged, s.RevocationReason));
        Assert.Same(IdentityErrors.InvalidRefreshToken, (await _harness.Refresh().HandleAsync(new RefreshTokenCommand(login.RefreshToken, _harness.Client), CancellationToken.None)).Error);

        var oldPassword = await _harness.Login().HandleAsync(new LoginCommand(IdentityTestHarness.Email, IdentityTestHarness.Password, null, null, _harness.Client), CancellationToken.None);
        Assert.Same(IdentityErrors.InvalidCredentials, oldPassword.Error);
        Assert.True((await _harness.Login().HandleAsync(new LoginCommand(IdentityTestHarness.Email, NewPassword, null, null, _harness.Client), CancellationToken.None)).IsSuccess);
    }

    [Fact]
    public async Task Wrong_current_password_is_rejected_and_counts_as_a_failed_attempt()
    {
        var user = await _harness.RegisterUserAsync();
        await _harness.LoginAsync();

        var result = await ChangeAsync(user.Id, "Wrong-password-1", NewPassword);

        Assert.Same(IdentityErrors.InvalidCurrentPassword, result.Error);
        Assert.Equal(1, user.FailedLoginAttempts);
        Assert.True(_harness.Store.Sessions.Single().IsActive(_harness.Clock.UtcNow));
    }

    [Fact]
    public async Task Locked_account_cannot_change_the_password()
    {
        var user = await _harness.RegisterUserAsync();
        for (var i = 0; i < _harness.Policy.MaxFailedLoginAttempts; i++)
        {
            await ChangeAsync(user.Id, "Wrong-password-1", NewPassword);
        }

        var result = await ChangeAsync(user.Id, IdentityTestHarness.Password, NewPassword);

        Assert.Same(IdentityErrors.AccountTemporarilyLocked, result.Error);
    }

    [Theory]
    [InlineData(IdentityTestHarness.Password, null, "Auth.PasswordUnchanged")]
    [InlineData("weak", null, "Password.TooShort")]
    [InlineData(NewPassword, "Mismatch-pass-9", "Auth.PasswordsDoNotMatch")]
    public async Task New_password_is_validated(string next, string? confirm, string code)
    {
        var user = await _harness.RegisterUserAsync();
        var hashBefore = user.PasswordHash;

        var result = await ChangeAsync(user.Id, IdentityTestHarness.Password, next, confirm);

        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(hashBefore, user.PasswordHash);
    }
}
