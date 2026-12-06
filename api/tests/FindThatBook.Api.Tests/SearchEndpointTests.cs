using System.Net;
using System.Text.Json;
using FindThatBook.Api.Contracts;
using FindThatBook.Api.Tests.Support;

namespace FindThatBook.Api.Tests;

public sealed class SearchEndpointTests : IDisposable
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<(HttpStatusCode Status, JsonElement Body, HttpResponseMessage Response)> GetAsync(string url)
    {
        var response = await _factory.CreateClient().GetAsync(url, _ct);
        var text = await response.Content.ReadAsStringAsync(_ct);
        return (response.StatusCode, JsonDocument.Parse(text).RootElement, response);
    }

    [Fact]
    public async Task Search_returns_the_briefs_fields_in_snake_case()
    {
        var (status, body, _) = await GetAsync("/api/books/search?q=tolkien%20hobbit");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("tolkien hobbit", body.GetProperty("query").GetString());
        Assert.False(body.GetProperty("ai_assisted").GetBoolean()); // the stub AI is unavailable by default
        Assert.True(body.GetProperty("best_match").GetBoolean());
        Assert.Equal("literal", body.GetProperty("interpretation")[0].GetProperty("source").GetString());

        var top = body.GetProperty("results")[0];
        // The brief's sample fields…
        Assert.Equal("The Hobbit", top.GetProperty("title").GetString());
        Assert.Equal("J.R.R. Tolkien", top.GetProperty("author").GetString());
        Assert.Equal(1937, top.GetProperty("first_publish_year").GetInt32());
        Assert.StartsWith("Exact title match", top.GetProperty("explanation").GetString());
        // …plus ours.
        Assert.Equal("exact_title_primary_author", top.GetProperty("match_tier").GetString());
        Assert.Equal(1, top.GetProperty("tier").GetInt32());
        Assert.Equal("OL27482W", top.GetProperty("work_key").GetString());
        Assert.Equal("https://openlibrary.org/works/OL27482W", top.GetProperty("open_library_url").GetString());
        Assert.Equal("https://covers.openlibrary.org/b/id/14627509-M.jpg", top.GetProperty("cover_url").GetString());
        Assert.Equal("OL26320A", top.GetProperty("primary_authors")[0].GetProperty("key").GetString());

        var adaptation = body.GetProperty("results")[1];
        Assert.Equal(JsonValueKind.Null, adaptation.GetProperty("cover_url").ValueKind);
        Assert.Equal("adaptor", adaptation.GetProperty("contributors")[0].GetProperty("role").GetString());
    }

    [Fact]
    public async Task With_ai_working_explanations_come_from_ai_and_rerank_is_passed_through()
    {
        _factory.Ai.Working = true;

        var (_, body, _) = await GetAsync("/api/books/search?q=tolkien%20hobbit&rerank=true");

        Assert.True(body.GetProperty("ai_assisted").GetBoolean());
        Assert.True(body.GetProperty("reranked").GetBoolean());
        Assert.True(_factory.Ai.LastRerank);
        Assert.StartsWith("AI explains", body.GetProperty("results")[0].GetProperty("explanation").GetString());
    }

    [Theory]
    [InlineData("/api/books/search")]
    [InlineData("/api/books/search?q=")]
    [InlineData("/api/books/search?q=%20%20%09")]
    [InlineData("/api/books/search?q=%00%1B")]          // only control characters
    public async Task An_empty_query_is_a_validation_problem(string url)
    {
        var (status, body, response) = await GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Enter a title, an author or some keywords.", body.GetProperty("errors").GetProperty("q")[0].GetString());
        Assert.True(body.TryGetProperty("trace_id", out _));
    }

    [Fact]
    public async Task A_query_over_200_characters_is_a_validation_problem()
    {
        var (status, body, _) = await GetAsync("/api/books/search?q=" + new string('a', 201));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("200", body.GetProperty("errors").GetProperty("q")[0].GetString());
    }

    [Fact]
    public async Task Control_characters_and_extra_spaces_are_cleaned_before_searching()
    {
        var (_, body, _) = await GetAsync("/api/books/search?q=%20tolkien%00%20%20%E2%80%8Bhobbit%20");

        Assert.Equal("tolkien hobbit", body.GetProperty("query").GetString());
    }

    [Fact]
    public async Task No_matches_is_an_empty_list_not_an_error()
    {
        _factory.Catalog.Empty = true;

        var (status, body, _) = await GetAsync("/api/books/search?q=zzzz");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0, body.GetProperty("results").GetArrayLength());
        Assert.False(body.GetProperty("best_match").GetBoolean());
    }

    [Fact]
    public async Task Catalog_down_is_a_503_problem()
    {
        _factory.Catalog.Down = true;

        var (status, body, _) = await GetAsync("/api/books/search?q=hobbit");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("Book search is temporarily unavailable", body.GetProperty("title").GetString());
        Assert.True(body.TryGetProperty("trace_id", out _));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task A_search_over_budget_is_a_504_problem()
    {
        _factory.Settings["Search:TotalBudget"] = "00:00:00.5";
        _factory.Catalog.Delay = TimeSpan.FromSeconds(5);

        var (status, body, _) = await GetAsync("/api/books/search?q=hobbit");

        Assert.Equal(HttpStatusCode.GatewayTimeout, status);
        Assert.Equal("The search took too long", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Searches_over_the_rate_limit_get_a_429_problem()
    {
        _factory.Settings["RateLimiting:PermitLimit"] = "2";
        _factory.Settings["RateLimiting:WindowSeconds"] = "60";
        var client = _factory.CreateClient();

        await client.GetAsync("/api/books/search?q=hobbit", _ct);
        await client.GetAsync("/api/books/search?q=hobbit", _ct);
        var third = await client.GetAsync("/api/books/search?q=hobbit", _ct);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
        Assert.True(third.Headers.Contains("Retry-After"));
        using var body = JsonDocument.Parse(await third.Content.ReadAsStringAsync(_ct));
        Assert.Equal("Too many searches", body.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Rate_limiting_can_be_switched_off()
    {
        _factory.Settings["RateLimiting:Enabled"] = "false";
        _factory.Settings["RateLimiting:PermitLimit"] = "1";
        var client = _factory.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => client.GetAsync("/api/books/search?q=hobbit", _ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
    }

    [Theory]
    [InlineData("OL27482W", true)]
    [InlineData("OL1W", true)]
    [InlineData("OL26320A", false)]                     // an author key, not a work
    [InlineData("javascript:alert(1)", false)]
    [InlineData("OL1W/../../evil", false)]
    public void Links_are_only_built_from_real_work_keys(string key, bool expected) =>
        Assert.Equal(expected, SearchMapping.IsWorkKey(key));
}
