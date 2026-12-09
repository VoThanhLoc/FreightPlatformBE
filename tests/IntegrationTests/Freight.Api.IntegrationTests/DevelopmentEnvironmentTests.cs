using Freight.Api.IntegrationTests.Support;

namespace Freight.Api.IntegrationTests;

public sealed class DevelopmentEnvironmentTests(DevelopmentApiFactory factory) : IClassFixture<DevelopmentApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Unexpected_exception_includes_exception_type_but_no_message_or_stack_trace()
    {
        var problem = await _client.GetProblemAsync("/_test/unexpected/dev");

        problem.AssertStandardShape(500, "/_test/unexpected/dev");
        Assert.Equal(typeof(InvalidOperationException).FullName, problem.String("exceptionType"));
        problem.AssertContainsNoInternals();
    }

    [Fact]
    public async Task OpenApi_document_is_available()
    {
        var response = await _client.GetAsync("/openapi/v1.json");

        Assert.Equal(200, (int)response.StatusCode);
    }
}
