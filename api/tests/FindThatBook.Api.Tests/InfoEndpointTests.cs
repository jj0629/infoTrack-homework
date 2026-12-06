using System.Net;
using System.Text.Json;
using FindThatBook.Api.Tests.Support;
using FindThatBook.Core.Ports;

namespace FindThatBook.Api.Tests;

public sealed class InfoEndpointTests : IDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<JsonElement> GetJsonAsync(string url)
    {
        var response = await _factory.CreateClient().GetAsync(url, _ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct)).RootElement;
    }

    [Fact]
    public async Task Ranking_rules_come_from_core_in_tier_order()
    {
        var body = await GetJsonAsync("/api/ranking-rules");

        var tiers = body.GetProperty("tiers").EnumerateArray().ToList();
        Assert.Equal([1, 2, 3, 4, 5], tiers.Select(t => t.GetProperty("tier").GetInt32()));
        Assert.Equal("exact_title_primary_author", tiers[0].GetProperty("key").GetString());
        Assert.Equal("hobbit dixon", tiers[1].GetProperty("example_query").GetString());
        Assert.Equal(4, body.GetProperty("within_tier_order").GetArrayLength());
    }

    [Fact]
    public async Task About_reports_the_configuration_actually_in_use()
    {
        _factory.Settings["RateLimiting:PermitLimit"] = "500";
        _factory.Settings["Gemini:Model"] = "gemini-test-model";

        var body = await GetJsonAsync("/api/about");

        Assert.Equal("Justin Neft", body.GetProperty("author").GetString());
        Assert.Equal("gemini-test-model", body.GetProperty("ai").GetProperty("model").GetString());
        Assert.False(body.GetProperty("ai").GetProperty("configured").GetBoolean());
        var limits = body.GetProperty("limits");
        Assert.Equal(200, limits.GetProperty("max_query_length").GetInt32());
        Assert.Equal(5, limits.GetProperty("max_results").GetInt32());
        Assert.Equal(10, limits.GetProperty("search_budget_seconds").GetDouble());
        Assert.Equal(500, limits.GetProperty("rate_limit").GetProperty("permit_limit").GetInt32());
    }

    [Fact]
    public async Task About_shows_ai_as_configured_when_a_key_is_set()
    {
        _factory.Settings["Gemini:ApiKey"] = "any-key";

        var body = await GetJsonAsync("/api/about");

        Assert.True(body.GetProperty("ai").GetProperty("configured").GetBoolean());
        Assert.DoesNotContain("any-key", body.ToString()); // the key itself is never exposed
    }

    [Fact]
    public async Task Status_reports_each_dependency_and_is_cached()
    {
        _factory.Probes["open_library"] = DependencyState.NoConnection;

        var first = await GetJsonAsync("/api/status");
        var second = await GetJsonAsync("/api/status");

        Assert.Equal("live", first.GetProperty("api").GetString());
        Assert.Equal("not_configured", first.GetProperty("gemini").GetString());
        Assert.Equal("no_connection", first.GetProperty("open_library").GetString());
        Assert.Equal(first.GetProperty("checked_at").GetString(), second.GetProperty("checked_at").GetString());
        Assert.Equal(2, _factory.ProbeCalls); // two probes, run once: the second request was served from the cache
    }
}
