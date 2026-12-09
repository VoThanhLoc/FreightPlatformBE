using System.Net.Http.Json;
using Freight.Api.IntegrationTests.Support;

namespace Freight.Api.IntegrationTests;

public sealed class ResultMappingTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Successful_result_can_return_204()
    {
        var response = await _client.GetAsync("/_test/result/no-content");

        Assert.Equal(204, (int)response.StatusCode);
    }

    [Fact]
    public async Task Successful_typed_result_can_return_200_with_value()
    {
        var id = Guid.NewGuid();

        var response = await _client.GetAsync($"/_test/result/items/{id}");

        Assert.Equal(200, (int)response.StatusCode);
        var item = await response.Content.ReadFromJsonAsync<TestEndpointsController.ItemDto>();
        Assert.Equal(id, item!.Id);
    }

    [Fact]
    public async Task Successful_typed_result_can_return_201_with_location()
    {
        var response = await _client.PostAsJsonAsync("/_test/result/items", new { Name = "Container" });

        Assert.Equal(201, (int)response.StatusCode);
        var item = await response.Content.ReadFromJsonAsync<TestEndpointsController.ItemDto>();
        Assert.Equal("Container", item!.Name);
        Assert.EndsWith($"/_test/result/items/{item.Id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(0, 422)] // Failure
    [InlineData(1, 400)] // Validation
    [InlineData(2, 404)] // NotFound
    [InlineData(3, 409)] // Conflict
    [InlineData(4, 401)] // Unauthorized
    [InlineData(5, 403)] // Forbidden
    public async Task Failed_result_returns_problem_details_with_mapped_status(int errorType, int expectedStatus)
    {
        var problem = await _client.GetProblemAsync($"/_test/result/failure/{errorType}");

        problem.AssertStandardShape(expectedStatus, $"/_test/result/failure/{errorType}");
        Assert.Equal("Test.Failure", problem.String("errorCode"));
        Assert.Equal("A safe, client-facing message.", problem.String("detail"));
    }

    [Fact]
    public async Task Failed_result_with_undefined_error_type_returns_500()
    {
        var problem = await _client.GetProblemAsync("/_test/result/failure/999");

        problem.AssertStandardShape(500, "/_test/result/failure/999");
        Assert.Equal("Test.Failure", problem.String("errorCode"));
    }

    [Fact]
    public async Task Failed_typed_result_returns_problem_details()
    {
        var problem = await _client.GetProblemAsync("/_test/result/typed-failure");

        problem.AssertStandardShape(404, "/_test/result/typed-failure");
        Assert.Equal("Item.NotFound", problem.String("errorCode"));
    }
}
