using System.Net;
using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.Gemini;
using FindThatBook.Infrastructure.OpenLibrary;
using FindThatBook.Infrastructure.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Infrastructure.Tests;

public sealed class ProbeTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static IDependencyProbe Probe<T>(FakeHttpHandler network, string? geminiKey = "key-1") where T : class, IDependencyProbe
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = geminiKey,
            ["OpenLibrary:RequestsPerSecond"] = "1000",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenLibraryCatalog(configuration);
        services.AddGemini(configuration);
        services.AddHttpClient<T>().ConfigurePrimaryHttpMessageHandler(() => network);
        return services.BuildServiceProvider().GetRequiredService<T>();
    }

    [Fact]
    public async Task Open_library_probe_makes_one_tiny_search()
    {
        var network = new FakeHttpHandler(_ => FakeHttpHandler.Json("""{"docs":[]}"""));

        Assert.Equal(DependencyState.Live, await Probe<OpenLibraryProbe>(network).CheckAsync(_ct));
        Assert.Equal(OpenLibraryProbe.ProbePath, Assert.Single(network.Requests).RequestUri!.PathAndQuery);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task Open_library_probe_reports_errors_as_no_connection(HttpStatusCode status) =>
        Assert.Equal(DependencyState.NoConnection,
            await Probe<OpenLibraryProbe>(new FakeHttpHandler(_ => new HttpResponseMessage(status))).CheckAsync(_ct));

    [Fact]
    public async Task Open_library_probe_reports_network_failure_as_no_connection() =>
        Assert.Equal(DependencyState.NoConnection,
            await Probe<OpenLibraryProbe>(new FakeHttpHandler(_ => throw new HttpRequestException("offline"))).CheckAsync(_ct));

    [Fact]
    public async Task Gemini_probe_looks_up_the_model_without_generating()
    {
        var network = new FakeHttpHandler(_ => FakeHttpHandler.Json("""{"name":"models/gemini-3.5-flash-lite"}"""));

        Assert.Equal(DependencyState.Live, await Probe<GeminiProbe>(network).CheckAsync(_ct));
        var request = Assert.Single(network.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/v1beta/models/gemini-3.5-flash-lite", request.RequestUri!.AbsolutePath);
        Assert.Equal("key-1", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
    }

    [Fact]
    public async Task Gemini_probe_without_a_key_is_not_configured_and_makes_no_call()
    {
        var network = new FakeHttpHandler(_ => throw new InvalidOperationException("should not be called"));

        Assert.Equal(DependencyState.NotConfigured, await Probe<GeminiProbe>(network, geminiKey: null).CheckAsync(_ct));
        Assert.Empty(network.Requests);
    }

    [Fact]
    public async Task Gemini_probe_with_a_bad_key_is_no_connection() =>
        Assert.Equal(DependencyState.NoConnection,
            await Probe<GeminiProbe>(new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden))).CheckAsync(_ct));
}
