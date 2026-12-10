using Identity.Domain.Users;
using Organizations.Domain.Common;

namespace Organizations.UnitTests.Domain;

/// <summary>
/// Invitations are matched against the normalized identifiers Identity stores. Organizations cannot reference Identity's
/// domain, so it has its own normalization; this test keeps both in step.
/// </summary>
public sealed class IdentifierParityTests
{
    [Theory]
    [InlineData("Driver.One@Example.com")]
    [InlineData("  spaced@example.com  ")]
    [InlineData("first.last+tag@sub.example.co.uk")]
    [InlineData("no-tld@localhost")]
    [InlineData("two@@example.com")]
    [InlineData("in valid@example.com")]
    [InlineData("Name <name@example.com>")]
    [InlineData("trailing.dot@example.com.")]
    [InlineData("")]
    [InlineData(null)]
    public void Email_normalization_matches_identity(string? input) =>
        Assert.Equal(EmailAddress.Normalize(input), ContactIdentifiers.NormalizeEmail(input));

    [Theory]
    [InlineData("+84901234567")]
    [InlineData("+84 (90) 123-4567")]
    [InlineData("0084901234567")]
    [InlineData("0901234567")]
    [InlineData("+0901234567")]
    [InlineData("+1234567")]
    [InlineData("+1234567890123456")]
    [InlineData("+84 90 abc")]
    [InlineData("")]
    [InlineData(null)]
    public void Phone_normalization_matches_identity(string? input) =>
        Assert.Equal(PhoneNumber.Normalize(input), ContactIdentifiers.NormalizePhoneNumber(input));
}
