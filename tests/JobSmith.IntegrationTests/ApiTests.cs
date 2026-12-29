using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace JobSmith.IntegrationTests;

/// <summary>Starts the real API, including its own service registrations.</summary>
public sealed class ApiTests(JobSmithFixture fixture) : IClassFixture<JobSmithFixture>, IDisposable
{
    private readonly WebApplicationFactory<Program> _api = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseEnvironment("Development");
        host.UseSetting("ConnectionStrings:Postgres", fixture.ConnectionString);
    });

    public void Dispose() => _api.Dispose();

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Fact]
    public async Task Submitted_job_is_accepted_and_can_be_read_back()
    {
        using var client = _api.CreateClient();

        var response = await client.PostAsync("/jobs", Json(
            """{ "type": "generate-report", "payload": { "title": "Test", "lines": [] } }"""));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var job = await client.GetFromJsonAsync<JsonElement>(response.Headers.Location);
        Assert.Equal("Pending", job.GetProperty("status").GetString());
        Assert.Equal("generate-report", job.GetProperty("type").GetString());
    }

    [Theory]
    [InlineData("""{ "type": "nope", "payload": {} }""")]
    [InlineData("""{ "payload": {} }""")]
    [InlineData("""{ "type": "send-email" }""")]
    [InlineData("""{ "type": "send-email", "payload": "text" }""")]
    [InlineData("""{ not json""")]
    public async Task Invalid_request_is_rejected(string body)
    {
        using var client = _api.CreateClient();

        var response = await client.PostAsync("/jobs", Json(body));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_job_returns_not_found()
    {
        using var client = _api.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/jobs/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_checks_pass(string path)
    {
        using var client = _api.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(path)).StatusCode);
    }
}
