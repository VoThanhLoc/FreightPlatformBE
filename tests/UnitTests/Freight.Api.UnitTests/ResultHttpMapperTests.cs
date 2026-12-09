using BuildingBlocks.Application.Results;
using Freight.Api.Extensions;

namespace Freight.Api.UnitTests;

public sealed class ResultHttpMapperTests
{
    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.Unauthorized, 401)]
    [InlineData(ErrorType.Forbidden, 403)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Failure, 422)]
    public void Maps_each_error_type_to_its_status_code(ErrorType errorType, int expectedStatusCode)
    {
        Assert.Equal(expectedStatusCode, ResultHttpMapper.GetStatusCode(errorType));
    }

    [Fact]
    public void Every_defined_error_type_is_explicitly_mapped()
    {
        foreach (var errorType in Enum.GetValues<ErrorType>())
        {
            Assert.NotEqual(500, ResultHttpMapper.GetStatusCode(errorType));
        }
    }

    [Fact]
    public void Undefined_error_type_maps_to_500_not_to_a_client_error()
    {
        Assert.Equal(500, ResultHttpMapper.GetStatusCode((ErrorType)999));
    }
}
