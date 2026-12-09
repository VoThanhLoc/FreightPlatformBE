using Identity.Application.Abstractions;
using Identity.Infrastructure.Security;
using Identity.UnitTests.Support;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Identity.UnitTests.Infrastructure;

public sealed class JwtAccessTokenIssuerTests
{
    private readonly JwtOptions _options = SecurityTests.ValidJwtOptions();
    private readonly FakeClock _clock = new() { UtcNow = DateTimeOffset.UtcNow };

    private JwtAccessTokenIssuer Issuer() => new(Options.Create(_options), _clock);

    private TokenValidationParameters Parameters(SecurityKey? key = null) => new()
    {
        ValidIssuer = _options.Issuer,
        ValidAudience = _options.Audience,
        IssuerSigningKey = key ?? _options.CreateSigningKey(),
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.Zero,
    };

    [Fact]
    public async Task Token_carries_subject_session_jti_roles_and_lifetime_but_no_personal_data()
    {
        var userId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var issued = Issuer().Issue(userId, sessionId, ["PLATFORM_ADMIN"]);
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(issued.Value, Parameters());

        Assert.True(validation.IsValid, validation.Exception?.Message);
        var token = (JsonWebToken)validation.SecurityToken;
        Assert.Equal(userId.ToString(), token.Subject);
        Assert.Equal(sessionId.ToString(), token.GetClaim(AccessTokenClaims.SessionId).Value);
        Assert.False(string.IsNullOrEmpty(token.Id));
        Assert.Equal(["PLATFORM_ADMIN"], token.Claims.Where(c => c.Type == AccessTokenClaims.Role).Select(c => c.Value));
        Assert.Equal("HS256", token.Alg);
        Assert.Equal(_clock.UtcNow.AddMinutes(15).ToUnixTimeSeconds(), new DateTimeOffset(token.ValidTo).ToUnixTimeSeconds());
        Assert.Equal(_clock.UtcNow.ToUnixTimeSeconds(), new DateTimeOffset(token.IssuedAt).ToUnixTimeSeconds());
        Assert.Equal(issued.ExpiresAt, _clock.UtcNow.AddMinutes(15));
        Assert.DoesNotContain(token.Claims, c => c.Type is "email" or "phone_number" or "name");
    }

    [Fact]
    public void Each_token_has_a_unique_jti_and_no_role_claim_without_roles()
    {
        var first = new JsonWebToken(Issuer().Issue(Guid.NewGuid(), Guid.NewGuid(), []).Value);
        var second = new JsonWebToken(Issuer().Issue(Guid.NewGuid(), Guid.NewGuid(), []).Value);

        Assert.NotEqual(first.Id, second.Id);
        Assert.DoesNotContain(first.Claims, c => c.Type == AccessTokenClaims.Role);
    }

    [Fact]
    public async Task Token_signed_with_another_key_or_expired_is_rejected()
    {
        var issued = Issuer().Issue(Guid.NewGuid(), Guid.NewGuid(), []);
        var otherKey = SecurityTests.ValidJwtOptions().CreateSigningKey();

        Assert.False((await new JsonWebTokenHandler().ValidateTokenAsync(issued.Value, Parameters(otherKey))).IsValid);

        _clock.UtcNow = DateTimeOffset.UtcNow.AddHours(-1);
        var expired = Issuer().Issue(Guid.NewGuid(), Guid.NewGuid(), []);
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(expired.Value, Parameters());
        Assert.IsType<SecurityTokenExpiredException>(result.Exception);
    }
}
