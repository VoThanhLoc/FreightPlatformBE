using System.Security.Cryptography;
using Identity.Domain.Sessions;

namespace Identity.UnitTests.Domain;

public sealed class UserSessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(10);

    private static byte[] NewHash() => RandomNumberGenerator.GetBytes(32);

    private static UserSession StartSession() =>
        UserSession.Start(Guid.NewGuid(), DeviceInfo.Create("Pixel", null, "198.51.100.1", "ua"), NewHash(), Now, SessionLifetime, TokenLifetime);

    [Fact]
    public void Start_issues_one_active_token_bound_to_the_session()
    {
        var session = StartSession();
        var token = Assert.Single(session.RefreshTokens);

        Assert.True(session.IsActive(Now));
        Assert.True(token.IsActive(Now));
        Assert.Equal(session.Id, token.UserSessionId);
        Assert.Equal(session.UserId, token.UserId);
        Assert.Equal(Now + TokenLifetime, token.ExpiresAt);
        Assert.Equal(Now + SessionLifetime, session.ExpiresAt);
    }

    [Fact]
    public void Refresh_revokes_the_presented_token_and_issues_a_successor()
    {
        var session = StartSession();
        var first = session.RefreshTokens.Single();

        var result = session.Refresh(first.Id, NewHash(), Now.AddHours(1), TokenLifetime, Grace, "198.51.100.2");

        Assert.Equal(RefreshStatus.Rotated, result.Status);
        Assert.True(first.IsRevoked);
        Assert.Equal(RevocationReason.Rotated, first.RevocationReason);
        Assert.Equal(result.NewToken!.Id, first.ReplacedByTokenId);
        Assert.Equal("198.51.100.2", first.RevokedByIp);
        Assert.True(result.NewToken.IsActive(Now.AddHours(1)));
        Assert.Equal(Now.AddHours(1), session.LastActivityAt);
    }

    [Fact]
    public void Presenting_a_rotated_token_again_is_reuse_and_revokes_the_whole_family()
    {
        var session = StartSession();
        var first = session.RefreshTokens.Single();
        var successor = session.Refresh(first.Id, NewHash(), Now, TokenLifetime, Grace, null).NewToken!;

        var reuse = session.Refresh(first.Id, NewHash(), Now.AddMinutes(5), TokenLifetime, Grace, "192.0.2.66");

        Assert.Equal(RefreshStatus.ReuseDetected, reuse.Status);
        Assert.Null(reuse.NewToken);
        Assert.False(session.IsActive(Now.AddMinutes(5)));
        Assert.Equal(RevocationReason.ReuseDetected, session.RevocationReason);
        Assert.True(successor.IsRevoked);
        Assert.Equal(RevocationReason.ReuseDetected, successor.RevocationReason);
        Assert.Equal(2, session.RefreshTokens.Count); // no token issued for the reuse attempt
    }

    [Fact]
    public void Rotated_token_presented_again_within_the_grace_period_is_rejected_without_revoking_anything()
    {
        var session = StartSession();
        var first = session.RefreshTokens.Single();
        var successor = session.Refresh(first.Id, NewHash(), Now, TokenLifetime, Grace, null).NewToken!;

        var retry = session.Refresh(first.Id, NewHash(), Now + Grace - TimeSpan.FromMilliseconds(1), TokenLifetime, Grace, null);

        Assert.Equal(RefreshStatus.AlreadyRotated, retry.Status);
        Assert.Null(retry.NewToken);
        Assert.True(session.IsActive(Now + Grace));
        Assert.True(successor.IsActive(Now + Grace));
        Assert.Equal(2, session.RefreshTokens.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Reuse_at_or_after_the_end_of_the_grace_period_revokes_the_session(int graceSeconds)
    {
        var grace = TimeSpan.FromSeconds(graceSeconds);
        var session = StartSession();
        var first = session.RefreshTokens.Single();
        session.Refresh(first.Id, NewHash(), Now, TokenLifetime, grace, null);

        var reuse = session.Refresh(first.Id, NewHash(), Now + grace, TokenLifetime, grace, null);

        Assert.Equal(RefreshStatus.ReuseDetected, reuse.Status);
        Assert.False(session.IsActive(Now + grace));
    }

    [Fact]
    public void Rotated_token_of_an_already_revoked_session_is_simply_rejected()
    {
        var session = StartSession();
        var first = session.RefreshTokens.Single();
        session.Refresh(first.Id, NewHash(), Now, TokenLifetime, Grace, null);
        session.Revoke(Now.AddMinutes(1), RevocationReason.Logout, null);

        var result = session.Refresh(first.Id, NewHash(), Now.AddMinutes(2), TokenLifetime, Grace, null);

        Assert.Equal(RefreshStatus.TokenRevoked, result.Status);
        Assert.Equal(RevocationReason.Logout, session.RevocationReason);
    }

    [Fact]
    public void Expired_token_is_rejected_without_rotation()
    {
        var session = StartSession();
        var token = session.RefreshTokens.Single();

        var result = session.Refresh(token.Id, NewHash(), Now + TokenLifetime, TokenLifetime, Grace, null);

        Assert.Equal(RefreshStatus.TokenExpired, result.Status);
        Assert.False(token.IsRevoked);
        Assert.Single(session.RefreshTokens);
    }

    [Fact]
    public void Token_of_a_revoked_session_is_rejected()
    {
        var session = StartSession();
        var token = session.RefreshTokens.Single();
        session.Revoke(Now, RevocationReason.Logout, null);

        var result = session.Refresh(token.Id, NewHash(), Now.AddMinutes(1), TokenLifetime, Grace, null);

        Assert.Equal(RefreshStatus.TokenRevoked, result.Status);
        Assert.Equal(RevocationReason.Logout, session.RevocationReason); // not escalated to reuse
    }

    [Fact]
    public void Token_lifetime_never_exceeds_the_session_lifetime()
    {
        var session = UserSession.Start(Guid.NewGuid(), DeviceInfo.Create(null, null, null, null), NewHash(), Now, TimeSpan.FromDays(10), TokenLifetime);
        var token = session.RefreshTokens.Single();

        var result = session.Refresh(token.Id, NewHash(), Now.AddDays(5), TokenLifetime, Grace, null);

        Assert.Equal(Now.AddDays(10), result.NewToken!.ExpiresAt);
    }

    [Fact]
    public void Expired_session_does_not_rotate()
    {
        var session = UserSession.Start(Guid.NewGuid(), DeviceInfo.Create(null, null, null, null), NewHash(), Now, TimeSpan.FromDays(7), TokenLifetime);
        var token = session.RefreshTokens.Single();

        var result = session.Refresh(token.Id, NewHash(), Now.AddDays(7), TokenLifetime, Grace, null);

        Assert.Equal(RefreshStatus.SessionInactive, result.Status);
    }

    [Fact]
    public void Revoke_is_idempotent_and_keeps_the_first_reason()
    {
        var session = StartSession();
        session.Revoke(Now, RevocationReason.Logout, "198.51.100.1");
        session.Revoke(Now.AddMinutes(1), RevocationReason.LogoutAll, null);

        Assert.Equal(RevocationReason.Logout, session.RevocationReason);
        Assert.Equal(Now, session.RevokedAt);
        Assert.All(session.RefreshTokens, t => Assert.True(t.IsRevoked));
    }

    [Fact]
    public void Device_info_is_trimmed_and_truncated()
    {
        var device = DeviceInfo.Create("  ", new string('d', 300), " 10.0.0.1 ", new string('u', 1000));

        Assert.Null(device.DeviceName);
        Assert.Equal(DeviceInfo.DeviceIdMaxLength, device.DeviceId!.Length);
        Assert.Equal("10.0.0.1", device.IpAddress);
        Assert.Equal(DeviceInfo.UserAgentMaxLength, device.UserAgent!.Length);
    }
}
