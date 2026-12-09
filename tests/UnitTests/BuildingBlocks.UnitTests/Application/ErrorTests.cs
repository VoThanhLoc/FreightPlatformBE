using BuildingBlocks.Application.Results;

namespace BuildingBlocks.UnitTests.Application;

public sealed class ErrorTests
{
    public static TheoryData<Func<string, string, Error>, ErrorType> Factories => new()
    {
        { Error.Failure, ErrorType.Failure },
        { Error.Validation, ErrorType.Validation },
        { Error.NotFound, ErrorType.NotFound },
        { Error.Conflict, ErrorType.Conflict },
        { Error.Unauthorized, ErrorType.Unauthorized },
        { Error.Forbidden, ErrorType.Forbidden },
    };

    [Theory]
    [MemberData(nameof(Factories))]
    public void Factory_methods_set_code_message_and_type(Func<string, string, Error> factory, ErrorType expectedType)
    {
        var error = factory("Some.Code", "Some message");

        Assert.Equal("Some.Code", error.Code);
        Assert.Equal("Some message", error.Message);
        Assert.Equal(expectedType, error.Type);
    }

    [Fact]
    public void Default_type_is_failure()
    {
        Assert.Equal(ErrorType.Failure, new Error("Code", "Message").Type);
    }

    [Fact]
    public void Errors_with_same_values_are_equal()
    {
        Assert.Equal(Error.NotFound("A", "B"), Error.NotFound("A", "B"));
        Assert.NotEqual(Error.NotFound("A", "B"), Error.Conflict("A", "B"));
    }

    [Theory]
    [InlineData("", "Message")]
    [InlineData(" ", "Message")]
    [InlineData("Code", "")]
    [InlineData("Code", " ")]
    public void Requires_code_and_message(string code, string message)
    {
        Assert.Throws<ArgumentException>(() => new Error(code, message));
    }
}
