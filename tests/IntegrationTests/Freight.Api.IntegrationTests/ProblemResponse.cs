using System.Net.Http.Json;
using System.Text.Json;

namespace Freight.Api.IntegrationTests;

internal sealed class ProblemResponse
{
    private ProblemResponse(HttpResponseMessage response, string body, JsonElement json)
    {
        Response = response;
        Body = body;
        Json = json;
    }

    public HttpResponseMessage Response { get; }

    public string Body { get; }

    public JsonElement Json { get; }

    public static async Task<ProblemResponse> ReadAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var json = JsonDocument.Parse(body).RootElement.Clone();
        return new ProblemResponse(response, body, json);
    }

    public string? String(string property) =>
        Json.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public bool Has(string property) => Json.TryGetProperty(property, out _);

    /// <summary>Asserts the standard ProblemDetails shape every FreightPlatform error response must have.</summary>
    public void AssertStandardShape(int expectedStatus, string expectedInstance)
    {
        Assert.Equal(expectedStatus, (int)Response.StatusCode);
        Assert.Equal("application/problem+json", Response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(expectedStatus, Json.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(String("type")), "type is missing");
        Assert.False(string.IsNullOrWhiteSpace(String("title")), "title is missing");
        Assert.Equal(expectedInstance, String("instance"));
        Assert.False(string.IsNullOrWhiteSpace(String("traceId")), "traceId is missing");
    }

    public void AssertContainsNoInternals()
    {
        Assert.DoesNotContain(Support.TestEndpointsController.SensitiveText, Body, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("   at ", Body, StringComparison.Ordinal);
        Assert.DoesNotContain("StackTrace", Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Connection failed", Body, StringComparison.Ordinal);
    }
}

internal static class HttpClientExtensions
{
    public static async Task<ProblemResponse> GetProblemAsync(this HttpClient client, string url) =>
        await ProblemResponse.ReadAsync(await client.GetAsync(url));

    public static async Task<ProblemResponse> PostProblemAsync<T>(this HttpClient client, string url, T body) =>
        await ProblemResponse.ReadAsync(await client.PostAsJsonAsync(url, body));
}
