using System.Security.Cryptography;
using System.Text;
using Identity.Infrastructure.Security;

namespace Identity.UnitTests.Infrastructure;

public sealed class SecurityTests
{
    [Fact]
    public void BCrypt_hash_is_salted_and_verifies_only_the_right_password()
    {
        var hasher = new BCryptPasswordHasher(4);

        var first = hasher.Hash("Correct-horse-42");
        var second = hasher.Hash("Correct-horse-42");

        Assert.NotEqual(first, second);
        Assert.DoesNotContain("Correct-horse-42", first, StringComparison.Ordinal);
        Assert.True(hasher.Verify("Correct-horse-42", first));
        Assert.False(hasher.Verify("correct-horse-42", first));
        Assert.False(hasher.Verify("Correct-horse-42", "not-a-bcrypt-hash"));
    }

    [Fact]
    public void Input_beyond_bcrypt_72_byte_limit_never_verifies_and_cannot_be_hashed()
    {
        var hasher = new BCryptPasswordHasher(4);
        var password72 = new string('a', 71) + "1";
        var hash = hasher.Hash(password72);

        Assert.True(hasher.Verify(password72, hash));
        Assert.False(hasher.Verify(password72 + "anything", hash)); // BCrypt alone would accept this
        Assert.Throws<ArgumentException>(() => hasher.Hash(password72 + "x"));
    }

    [Fact]
    public void Hash_with_a_lower_work_factor_needs_rehash()
    {
        var weakHash = new BCryptPasswordHasher(4).Hash("Correct-horse-42");

        Assert.True(new BCryptPasswordHasher(5).NeedsRehash(weakHash));
        Assert.False(new BCryptPasswordHasher(4).NeedsRehash(weakHash));
        Assert.Contains("$04$", weakHash, StringComparison.Ordinal);
    }

    [Fact]
    public void Refresh_tokens_are_256_bit_random_and_stored_as_sha256()
    {
        var generator = new RefreshTokenGenerator();

        var tokens = Enumerable.Range(0, 100).Select(_ => generator.Generate()).ToList();

        Assert.Equal(100, tokens.Select(t => t.Value).Distinct().Count());
        Assert.All(tokens, t =>
        {
            Assert.Equal(43, t.Value.Length);
            Assert.Equal(SHA256.HashData(Encoding.ASCII.GetBytes(t.Value)), t.Hash);
            Assert.Equal(t.Hash, generator.ComputeHash(t.Value));
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void Malformed_refresh_tokens_have_no_hash(string token) =>
        Assert.Null(new RefreshTokenGenerator().ComputeHash(token));

    [Fact]
    public void Jwt_options_require_a_strong_key_issuer_and_audience_and_short_lifetime()
    {
        Assert.Empty(ValidJwtOptions().Validate());

        var errors = new JwtOptions { AccessTokenLifetime = TimeSpan.FromDays(1) }.Validate().ToList();

        Assert.Contains(errors, e => e.Contains("Issuer", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Audience", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("SigningKey is not configured", StringComparison.Ordinal) && e.Contains("user-secrets", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("AccessTokenLifetime", StringComparison.Ordinal));

        var shortKey = ValidJwtOptions();
        shortKey.SigningKey = "too-short";
        Assert.Contains(shortKey.Validate(), e => e.Contains("at least 32 bytes", StringComparison.Ordinal));
    }

    internal static JwtOptions ValidJwtOptions() => new()
    {
        Issuer = "FreightPlatform",
        Audience = "FreightPlatform.Clients",
        SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)),
        AccessTokenLifetime = TimeSpan.FromMinutes(15),
    };
}
