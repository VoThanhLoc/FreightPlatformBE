using Identity.Domain.Users;

namespace Identity.UnitTests.Domain;

public sealed class IdentifierTests
{
    [Theory]
    [InlineData("  Driver.One@Example.COM ", "Driver.One@Example.COM", "driver.one@example.com")]
    [InlineData("a+tag@sub.example.vn", "a+tag@sub.example.vn", "a+tag@sub.example.vn")]
    public void Email_is_trimmed_and_normalized_to_lower_case(string input, string value, string normalized)
    {
        Assert.True(EmailAddress.TryCreate(input, out var email));
        Assert.Equal(value, email!.Value);
        Assert.Equal(normalized, email.Normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    [InlineData("a@b")]
    [InlineData("a b@example.com")]
    [InlineData("Name <a@example.com>")]
    [InlineData("a@example.com.")]
    public void Invalid_emails_are_rejected(string? input) => Assert.False(EmailAddress.TryCreate(input, out _));

    [Fact]
    public void Overlong_email_is_rejected() =>
        Assert.False(EmailAddress.TryCreate(new string('a', 250) + "@example.com", out _));

    [Theory]
    [InlineData("+84 901-234-567", "+84901234567")]
    [InlineData("0084901234567", "+84901234567")]
    [InlineData("+1 (415) 555.0100", "+14155550100")]
    public void Phone_numbers_are_normalized_to_E164(string input, string normalized)
    {
        Assert.True(PhoneNumber.TryCreate(input, out var phone));
        Assert.Equal(normalized, phone!.Normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0901234567")]
    [InlineData("+0901234567")]
    [InlineData("+84 90x 234 567")]
    [InlineData("+123")]
    [InlineData("+1234567890123456")]
    public void Invalid_phone_numbers_are_rejected(string? input) => Assert.False(PhoneNumber.TryCreate(input, out _));
}
