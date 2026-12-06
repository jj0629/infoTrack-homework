using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Api.Tests;

/// <summary>Checks the API host's cross-cutting behaviour: health, docs and the error format.</summary>
public sealed class HostTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_returns_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/health", _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(_ct));
    }

    [Fact]
    public async Task OpenApi_document_is_served_in_development()
    {
        var response = await factory.CreateClient().GetAsync("/openapi/v1.json", _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_route_returns_problem_details_with_snake_case_trace_id()
    {
        var response = await factory.CreateClient().GetAsync("/does-not-exist", _ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));
        Assert.Equal(404, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("trace_id").GetString()));
        Assert.False(body.RootElement.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task Unhandled_exception_returns_500_problem_details_without_stack_trace_in_production()
    {
        // Run as Production (no developer exception page) and add a route that throws.
        var client = factory.WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Production");
            host.ConfigureServices(services => services.AddSingleton<IStartupFilter, ThrowingRouteFilter>());
        }).CreateClient();

        var response = await client.GetAsync(ThrowingRouteFilter.Path, _ct);
        var text = await response.Content.ReadAsStringAsync(_ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(text);
        Assert.True(body.RootElement.TryGetProperty("trace_id", out _));
        Assert.DoesNotContain(ThrowingRouteFilter.Secret, text);
    }

    /// <summary>Adds a route that throws, after the app's own error-handling middleware.</summary>
    private sealed class ThrowingRouteFilter : IStartupFilter
    {
        public const string Path = "/__test/throw";
        public const string Secret = "internal detail that must not leak";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            next(app);
            app.Map(Path, branch => branch.Run(_ => throw new InvalidOperationException(Secret)));
        };
    }
}
