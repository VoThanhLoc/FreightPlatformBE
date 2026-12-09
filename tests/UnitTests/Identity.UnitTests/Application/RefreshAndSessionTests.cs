using BuildingBlocks.Application.Results;
using Identity.Application.Abstractions;
using Identity.Application.Authentication;
using Identity.Application.Common;
using Identity.Domain.Sessions;
using Identity.UnitTests.Support;

namespace Identity.UnitTests.Application;

public sealed class RefreshAndSessionTests
{
    private readonly IdentityTestHarness _harness = new();

    private Task<Result<AuthTokensDto>> RefreshAsync(string refreshToken) =>
        _harness.Refresh().HandleAsync(new RefreshTokenCommand(refreshToken, _harness.Client), CancellationToken.None);

    [Fact]
    public async Task Refresh_rotates_the_token_and_issues_a_new_access_token()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        _harness.Clock.Advance(TimeSpan.FromMinutes(20));

        var result = await RefreshAsync(login.RefreshToken);

        Assert.True(result.IsSuccess);
        Assert.NotEqual(login.RefreshToken, result.Value.RefreshToken);
        Assert.NotEqual(login.AccessToken, result.Value.AccessToken);
        Assert.Equal(login.SessionId, result.Value.SessionId);
        var session = Assert.Single(_harness.Store.Sessions);
        Assert.Equal(2, session.RefreshTokens.Count);
        Assert.Single(session.RefreshTokens, t => t.IsActive(_harness.Clock.UtcNow));
    }

    [Fact]
    public async Task Reusing_a_rotated_token_revokes_the_session_including_the_newest_token()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        var rotated = await RefreshAsync(login.RefreshToken);
        _harness.Clock.Advance(_harness.Policy.RefreshTokenReuseGracePeriod);

        var reuse = await RefreshAsync(login.RefreshToken);
        var legitimateAfterReuse = await RefreshAsync(rotated.Value.RefreshToken);

        Assert.Same(IdentityErrors.InvalidRefreshToken, reuse.Error);
        Assert.Same(IdentityErrors.InvalidRefreshToken, legitimateAfterReuse.Error);
        var session = Assert.Single(_harness.Store.Sessions);
        Assert.Equal(RevocationReason.ReuseDetected, session.RevocationReason);
        Assert.All(session.RefreshTokens, t => Assert.True(t.IsRevoked));
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        _harness.Clock.Advance(_harness.Policy.RefreshTokenLifetime);

        var result = await RefreshAsync(login.RefreshToken);

        Assert.Same(IdentityErrors.InvalidRefreshToken, result.Error);
        Assert.Equal(ErrorType.Unauthorized, result.Error!.Type);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task Unknown_or_malformed_refresh_tokens_are_rejected(string token)
    {
        await _harness.RegisterUserAsync();
        await _harness.LoginAsync();

        var result = await RefreshAsync(token);

        Assert.Same(IdentityErrors.InvalidRefreshToken, result.Error);
    }

    [Fact]
    public async Task Refresh_for_a_suspended_user_fails_and_revokes_the_session()
    {
        var user = await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        user.Suspend(_harness.Clock.UtcNow);

        var result = await RefreshAsync(login.RefreshToken);

        Assert.Same(IdentityErrors.InvalidRefreshToken, result.Error);
        Assert.Equal(RevocationReason.AccountInactive, _harness.Store.Sessions.Single().RevocationReason);
    }

    [Fact]
    public async Task Losing_a_rotation_race_is_a_conflict_not_reuse_even_without_a_grace_period()
    {
        _harness.Policy.RefreshTokenReuseGracePeriod = TimeSpan.Zero;
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        _harness.Store.PlanSaveOutcome(SaveOutcome.ConcurrencyConflict);

        var result = await RefreshAsync(login.RefreshToken);

        Assert.Same(IdentityErrors.RefreshTokenAlreadyRotated, result.Error);
        Assert.Equal(ErrorType.Conflict, result.Error!.Type);
        Assert.Null(_harness.Store.Sessions.Single().RevokedAt);
    }

    [Fact]
    public async Task Immediate_second_use_within_the_grace_period_is_rejected_and_the_new_token_keeps_working()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        var rotated = await RefreshAsync(login.RefreshToken);

        var second = await RefreshAsync(login.RefreshToken);
        var next = await RefreshAsync(rotated.Value.RefreshToken);

        Assert.Same(IdentityErrors.RefreshTokenAlreadyRotated, second.Error);
        Assert.True(next.IsSuccess);
        Assert.Null(_harness.Store.Sessions.Single().RevokedAt);
    }

    [Fact]
    public async Task With_a_zero_grace_period_any_sequential_reuse_revokes_the_session()
    {
        _harness.Policy.RefreshTokenReuseGracePeriod = TimeSpan.Zero;
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        await RefreshAsync(login.RefreshToken);

        var reuse = await RefreshAsync(login.RefreshToken);

        Assert.Same(IdentityErrors.InvalidRefreshToken, reuse.Error);
        Assert.Equal(RevocationReason.ReuseDetected, _harness.Store.Sessions.Single().RevocationReason);
    }

    [Fact]
    public async Task Logout_revokes_the_session_and_is_idempotent()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        var command = new RefreshTokenCommand(login.RefreshToken, _harness.Client);

        var first = await _harness.Logout().HandleAsync(command, CancellationToken.None);
        var second = await _harness.Logout().HandleAsync(command, CancellationToken.None);
        var unknown = await _harness.Logout().HandleAsync(new RefreshTokenCommand("not-a-token", _harness.Client), CancellationToken.None);

        Assert.True(first.IsSuccess && second.IsSuccess && unknown.IsSuccess);
        var session = _harness.Store.Sessions.Single();
        Assert.Equal(RevocationReason.Logout, session.RevocationReason);
        Assert.Same(IdentityErrors.InvalidRefreshToken, (await RefreshAsync(login.RefreshToken)).Error);
        Assert.False(await _harness.Permissions().IsSessionActiveAsync(session.Id, session.UserId, CancellationToken.None));
    }

    [Fact]
    public async Task Logout_after_rotation_with_an_old_token_does_not_escalate_but_still_signs_out()
    {
        await _harness.RegisterUserAsync();
        var login = await _harness.LoginAsync();
        await RefreshAsync(login.RefreshToken);

        await _harness.Logout().HandleAsync(new RefreshTokenCommand(login.RefreshToken, _harness.Client), CancellationToken.None);

        Assert.Equal(RevocationReason.Logout, _harness.Store.Sessions.Single().RevocationReason);
    }

    [Fact]
    public async Task Logout_all_revokes_every_session_of_the_user_only()
    {
        var user = await _harness.RegisterUserAsync();
        await _harness.LoginAsync();
        await _harness.LoginAsync();
        await _harness.RegisterUserAsync("other@example.com");
        await _harness.LoginAsync("other@example.com");

        var result = await _harness.LogoutAll().HandleAsync(user.Id, _harness.Client, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.All(_harness.Store.Sessions.Where(s => s.UserId == user.Id), s =>
        {
            Assert.Equal(RevocationReason.LogoutAll, s.RevocationReason);
            Assert.All(s.RefreshTokens, t => Assert.True(t.IsRevoked));
        });
        Assert.Single(_harness.Store.Sessions, s => s.IsActive(_harness.Clock.UtcNow));
        Assert.Equal(3, _harness.Store.Sessions.Count); // revoked sessions are kept for audit
    }
}
