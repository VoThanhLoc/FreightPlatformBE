using BuildingBlocks.Application.Results;

namespace BuildingBlocks.UnitTests.Application;

public sealed class ResultTests
{
    [Fact]
    public void Success_has_success_state_and_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failure_has_failure_state_and_error()
    {
        var error = Error.Validation("Shipment.WeightInvalid", "Weight must be positive.");

        var result = Result.Failure(error);

        Assert.False(result.IsSuccess);
        Assert.True(result.IsFailure);
        Assert.Same(error, result.Error);
        Assert.Equal("Shipment.WeightInvalid", result.Error.Code);
        Assert.Equal("Weight must be positive.", result.Error.Message);
    }

    [Fact]
    public void Failure_requires_an_error()
    {
        Assert.Throws<ArgumentNullException>(() => Result.Failure(null!));
    }
}
