using BuildingBlocks.Application.Results;

namespace BuildingBlocks.UnitTests.Application;

public sealed class ResultOfTTests
{
    [Fact]
    public void Success_carries_the_value()
    {
        var result = Result<int>.Success(42);

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public void Failure_carries_the_error_and_has_no_accessible_value()
    {
        var error = Error.NotFound("Shipment.NotFound", "Shipment was not found.");

        var result = Result<string>.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Same(error, result.Error);
        var exception = Assert.Throws<InvalidOperationException>(() => result.Value);
        Assert.Contains("Shipment.NotFound", exception.Message);
    }

    [Fact]
    public void Failure_requires_an_error()
    {
        Assert.Throws<ArgumentNullException>(() => Result<int>.Failure(null!));
    }

    [Fact]
    public void Generic_factories_on_Result_produce_equivalent_results()
    {
        var success = Result.Success("value");
        var failure = Result.Failure<string>(Error.Conflict("C", "M"));

        Assert.IsType<Result<string>>(success);
        Assert.Equal("value", success.Value);
        Assert.True(failure.IsFailure);
        Assert.Equal(ErrorType.Conflict, failure.Error.Type);
    }

    [Fact]
    public void Typed_result_is_usable_as_non_generic_result()
    {
        Result result = Result<int>.Failure(Error.Failure("F", "M"));

        Assert.True(result.IsFailure);
        Assert.Equal("F", result.Error.Code);
    }
}
