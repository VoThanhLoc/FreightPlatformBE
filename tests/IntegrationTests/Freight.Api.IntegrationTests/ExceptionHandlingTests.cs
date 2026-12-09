using Freight.Api.IntegrationTests.Support;
using Microsoft.Extensions.Logging;

namespace Freight.Api.IntegrationTests;

public sealed class ExceptionHandlingTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task DomainException_returns_422_with_error_code_and_domain_message()
    {
        var problem = await _client.GetProblemAsync("/_test/domain-exception");

        problem.AssertStandardShape(422, "/_test/domain-exception");
        Assert.Equal("Unprocessable Entity", problem.String("title"));
        Assert.Equal("https://tools.ietf.org/html/rfc4918#section-11.2", problem.String("type"));
        Assert.Equal("Shipment.AlreadyDelivered", problem.String("errorCode"));
        Assert.Equal("The shipment has already been delivered.", problem.String("detail"));
        problem.AssertContainsNoInternals();
    }

    [Fact]
    public async Task DomainException_is_logged_as_warning_not_error()
    {
        await _client.GetAsync("/_test/domain-exception");

        Assert.Contains(factory.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Shipment.AlreadyDelivered", StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Level >= LogLevel.Error && e.Exception is BuildingBlocks.Domain.DomainException);
    }

    [Fact]
    public async Task Unexpected_exception_returns_500_without_internal_details()
    {
        var problem = await _client.GetProblemAsync("/_test/unexpected/no-leak");

        problem.AssertStandardShape(500, "/_test/unexpected/no-leak");
        Assert.False(problem.Has("errorCode"));
        Assert.False(problem.Has("exceptionType"), "exceptionType must only be present in Development");
        Assert.Contains("traceId", problem.String("detail"), StringComparison.Ordinal);
        problem.AssertContainsNoInternals();
    }

    [Fact]
    public async Task Unexpected_exception_is_logged_exactly_once_with_the_exception()
    {
        var marker = Guid.NewGuid().ToString("N");

        await _client.GetAsync($"/_test/unexpected/{marker}");

        var entries = factory.Logs.Entries
            .Where(e => e.Exception?.Message.Contains(marker, StringComparison.Ordinal) == true)
            .ToList();
        var entry = Assert.Single(entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    [Fact]
    public async Task OperationCanceledException_not_caused_by_the_client_returns_500()
    {
        var problem = await _client.GetProblemAsync("/_test/operation-canceled");

        problem.AssertStandardShape(500, "/_test/operation-canceled");
    }

    [Fact]
    public async Task Unknown_route_returns_404_problem_details()
    {
        var problem = await _client.GetProblemAsync("/does-not-exist");

        problem.AssertStandardShape(404, "/does-not-exist");
    }

    [Fact]
    public async Task Model_validation_failure_returns_400_problem_details_with_errors()
    {
        var problem = await _client.PostProblemAsync("/_test/result/items", new { Name = (string?)null });

        problem.AssertStandardShape(400, "/_test/result/items");
        Assert.True(problem.Has("errors"));
    }

    [Fact]
    public async Task Health_check_still_works()
    {
        var response = await _client.GetAsync("/health");

        Assert.Equal(200, (int)response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_document_is_not_exposed_in_production()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(404, (int)response.StatusCode);
    }
}
