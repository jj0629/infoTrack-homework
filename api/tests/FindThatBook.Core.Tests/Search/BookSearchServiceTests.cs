using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Ports;
using FindThatBook.Core.Search;
using Microsoft.Extensions.Logging.Abstractions;

namespace FindThatBook.Core.Tests.Search;

public sealed class BookSearchServiceTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static readonly SearchSettings Fast = new()
    {
        TotalBudget = TimeSpan.FromSeconds(3),
        ExtractBudget = TimeSpan.FromMilliseconds(300),
        ExplainBudget = TimeSpan.FromMilliseconds(300),
        MinTimeForRefinement = TimeSpan.FromMilliseconds(200),
        MinTimeForExplain = TimeSpan.FromMilliseconds(100),
    };

    private static QueryHypothesis Literal(string? title = null, string? author = null, int? year = null) =>
        new(title, author, year, [], [], HypothesisKind.Literal);

    private static FakeCatalog HobbitCatalog(TimeSpan delay = default, bool down = false) => new(new()
    {
        [new CatalogSearch(Title: "hobbit", Author: "tolkien")] = "search_title-hobbit_author-tolkien",
        [new CatalogSearch(Query: "tolkien hobbit illustrated deluxe 1937")] = "search_q-tolkien-hobbit-illustrated-deluxe-1937",
    }) { Delay = delay, Down = down };

    private static BookSearchService Service(IBookCatalog catalog, IQueryExtractor extractor, IExplanationWriter writer, SearchSettings? settings = null) =>
        new(catalog, extractor, writer, settings ?? Fast, TimeProvider.System, NullLogger<BookSearchService>.Instance);

    private const string HobbitQuery = "tolkien hobbit illustrated deluxe 1937";

    [Fact]
    public async Task Happy_path_uses_ai_both_ways_and_searches_in_one_round()
    {
        var catalog = HobbitCatalog();
        var outcome = await Service(catalog, new FakeExtractor(Literal("hobbit", "tolkien", 1937)), new FakeWriter())
            .SearchAsync(HobbitQuery, rerank: false, _ct);

        Assert.True(outcome.AiAssisted);
        Assert.False(outcome.Reranked);
        Assert.Equal("OL27482W", outcome.Results[0].Work.WorkKey);
        Assert.Equal("AI: The Hobbit", outcome.Results[0].Explanation);

        // One round: structured + keyword searches only; roles fetched for the multi-author graphic novel.
        Assert.Equal(2, catalog.Searches.Count);
        Assert.Contains("OL219602W", catalog.RoleRequests);
        var graphicNovel = outcome.Results.Single(r => r.Work.WorkKey == "OL219602W");
        Assert.Contains(new Contributor("David Wenzel", "illustrator"), graphicNovel.Contributors);
        Assert.Equal(["understand", "search", "refine", "explain"], outcome.Steps.Keys);
    }

    [Fact]
    public async Task Without_ai_the_fallback_parser_and_templates_still_find_the_book()
    {
        var outcome = await Service(HobbitCatalog(), new FakeExtractor { Unavailable = true }, new FakeWriter { Unavailable = true })
            .SearchAsync(HobbitQuery, rerank: true, _ct);

        Assert.False(outcome.AiAssisted);
        Assert.False(outcome.Reranked);
        Assert.Equal("OL27482W", outcome.Results[0].Work.WorkKey);
        Assert.StartsWith("Exact title match", outcome.Results[0].Explanation);
        Assert.Equal(["tolkien", "hobbit"], Assert.Single(outcome.Interpretation).FreeTerms);
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task A_slow_extractor_is_abandoned_within_its_budget()
    {
        var extractor = new FakeExtractor(Literal("hobbit", "tolkien")) { Delay = TimeSpan.FromSeconds(5) };

        var outcome = await Service(HobbitCatalog(), extractor, new FakeWriter()).SearchAsync(HobbitQuery, rerank: false, _ct);

        Assert.False(outcome.AiAssisted);
        Assert.InRange(outcome.Steps["understand"], 250, 1500);
        Assert.Equal("OL27482W", outcome.Results[0].Work.WorkKey);
    }

    [Fact]
    public async Task An_empty_ai_answer_falls_back_to_the_parser_but_still_counts_as_ai()
    {
        var outcome = await Service(HobbitCatalog(), new FakeExtractor(), new FakeWriter()).SearchAsync(HobbitQuery, rerank: false, _ct);

        Assert.True(outcome.AiAssisted);
        Assert.NotEmpty(Assert.Single(outcome.Interpretation).FreeTerms);
    }

    [Fact]
    public async Task A_partly_explained_result_uses_templates_for_the_rest_and_is_not_ai_assisted()
    {
        var outcome = await Service(HobbitCatalog(), new FakeExtractor(Literal("hobbit", "tolkien")), new FakeWriter { Skip = ["r2"] })
            .SearchAsync(HobbitQuery, rerank: false, _ct);

        Assert.False(outcome.AiAssisted);
        Assert.StartsWith("AI:", outcome.Results[0].Explanation);
        Assert.DoesNotContain("AI:", outcome.Results[1].Explanation);
    }

    [Fact]
    public async Task Ai_reranking_only_reorders_within_a_tier()
    {
        // The AI asks for the exact reverse order. Only results sharing a tier may swap.
        var writer = new FakeWriter { Order = candidates => [.. candidates.Select(c => c.Id).Reverse()] };

        var plain = await Service(HobbitCatalog(), new FakeExtractor(Literal("hobbit", "tolkien")), new FakeWriter())
            .SearchAsync(HobbitQuery, rerank: false, _ct);
        var reranked = await Service(HobbitCatalog(), new FakeExtractor(Literal("hobbit", "tolkien")), writer)
            .SearchAsync(HobbitQuery, rerank: true, _ct);

        Assert.True(reranked.Reranked);
        Assert.Equal(plain.Results.Select(r => r.Tier), reranked.Results.Select(r => r.Tier));   // tiers stay in order
        var tier1 = (IEnumerable<RankedBook> results) => results.Where(r => r.Tier == MatchTier.ExactTitlePrimaryAuthor).Select(r => r.Work.WorkKey);
        Assert.Equal(tier1(plain.Results).Reverse(), tier1(reranked.Results));                    // but swap within tier 1
    }

    [Fact]
    public async Task Weak_first_round_results_trigger_a_second_round()
    {
        var catalog = new FakeCatalog(new()
        {
            [new CatalogSearch(Query: "hobbit dickens")] = "search_q-hobbit-dickens",
            [new CatalogSearch(Title: "hobbit")] = "search_title-hobbit",
        });

        var outcome = await Service(catalog, new FakeExtractor(Literal("hobbit", "dickens")), new FakeWriter())
            .SearchAsync("hobbit dickens", rerank: false, _ct);

        Assert.Contains(new CatalogSearch(Title: "hobbit"), catalog.Searches);                              // title-only retry
        Assert.Contains(new CatalogSearch(Author: "dickens", Sort: CatalogSort.Editions), catalog.Searches);  // author's top works
        Assert.Equal("OL27482W", outcome.Results[0].Work.WorkKey);
        Assert.Equal(MatchTier.Weak, outcome.Results[0].Tier);
    }

    [Fact]
    public async Task An_unavailable_catalog_fails_the_search()
    {
        await Assert.ThrowsAsync<CatalogUnavailableException>(() =>
            Service(HobbitCatalog(down: true), new FakeExtractor(Literal("hobbit", "tolkien")), new FakeWriter())
                .SearchAsync(HobbitQuery, rerank: false, _ct));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task A_catalog_slower_than_the_budget_times_out()
    {
        var settings = Fast with { TotalBudget = TimeSpan.FromMilliseconds(800) };

        await Assert.ThrowsAsync<SearchTimedOutException>(() =>
            Service(HobbitCatalog(delay: TimeSpan.FromSeconds(5)), new FakeExtractor(Literal("hobbit", "tolkien")), new FakeWriter(), settings)
                .SearchAsync(HobbitQuery, rerank: false, _ct));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task Caller_cancellation_is_not_a_timeout()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(100));

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Service(HobbitCatalog(delay: TimeSpan.FromSeconds(5)), new FakeExtractor(Literal("hobbit", "tolkien")), new FakeWriter())
                .SearchAsync(HobbitQuery, rerank: false, cancel.Token));

        Assert.IsNotType<SearchTimedOutException>(error);
    }

    [Fact]
    public void First_round_searches_the_best_structured_hypothesis_and_the_raw_query()
    {
        var hypotheses = new[] { new QueryHypothesis(null, null, null, [], ["x"], HypothesisKind.Literal), Literal("hobbit", "tolkien") };

        Assert.Equal(
            [new CatalogSearch(Title: "hobbit", Author: "tolkien"), new CatalogSearch(Query: "q")],
            BookSearchService.FirstRound("q", hypotheses));
    }
}
