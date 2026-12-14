using BuildingBlocks.Contracts;

namespace BuildingBlocks.UnitTests.Contracts;

public sealed class ResourceAccessResultTests
{
    [Fact]
    public void Allowed_carries_no_error()
    {
        var allowed = ResourceAccessResult.Allowed;

        Assert.True(allowed.IsAllowed);
        Assert.Equal(ResourceAccessOutcome.Allowed, allowed.Outcome);
        Assert.Null(allowed.ErrorCode);
        Assert.Null(allowed.ErrorMessage);
    }

    [Theory]
    [InlineData(ResourceAccessOutcome.NotFound)]
    [InlineData(ResourceAccessOutcome.Forbidden)]
    [InlineData(ResourceAccessOutcome.Rejected)]
    public void A_denial_keeps_the_owning_modules_code_and_message(ResourceAccessOutcome outcome)
    {
        var denied = ResourceAccessResult.Denied(outcome, "Vehicle.NotFound", "The vehicle was not found.");

        Assert.False(denied.IsAllowed);
        Assert.Equal((outcome, "Vehicle.NotFound", "The vehicle was not found."), (denied.Outcome, denied.ErrorCode, denied.ErrorMessage));
    }

    [Fact]
    public void A_denial_needs_a_denying_outcome_a_code_and_a_message()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceAccessResult.Denied(ResourceAccessOutcome.Allowed, "X.Y", "Message"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ResourceAccessResult.Denied((ResourceAccessOutcome)42, "X.Y", "Message"));
        Assert.Throws<ArgumentException>(() => ResourceAccessResult.Denied(ResourceAccessOutcome.Forbidden, " ", "Message"));
        Assert.Throws<ArgumentException>(() => ResourceAccessResult.Denied(ResourceAccessOutcome.Forbidden, "X.Y", ""));
    }
}
