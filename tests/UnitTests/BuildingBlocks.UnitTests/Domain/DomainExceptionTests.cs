using BuildingBlocks.Domain;

namespace BuildingBlocks.UnitTests.Domain;

public sealed class DomainExceptionTests
{
    [Fact]
    public void Exposes_code_and_message()
    {
        var exception = new DomainException("Shipment.AlreadyDelivered", "The shipment has already been delivered.");

        Assert.Equal("Shipment.AlreadyDelivered", exception.Code);
        Assert.Equal("The shipment has already been delivered.", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void Preserves_inner_exception()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new DomainException("Code", "Message", inner);

        Assert.Same(inner, exception.InnerException);
        Assert.Equal("Code", exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Requires_a_code(string code)
    {
        Assert.Throws<ArgumentException>(() => new DomainException(code, "Message"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Requires_a_message(string message)
    {
        Assert.Throws<ArgumentException>(() => new DomainException("Code", message));
    }

    [Fact]
    public void Can_be_thrown_and_caught_as_domain_exception()
    {
        static void ViolateRule() => throw new DomainException("Rule.Violated", "Rule violated.");

        var caught = Assert.Throws<DomainException>(ViolateRule);

        Assert.Equal("Rule.Violated", caught.Code);
    }
}
