using System.Diagnostics;
using System.Net;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.Tests.Support;
using static FindThatBook.Infrastructure.Tests.Support.FakeHttpHandler;

namespace FindThatBook.Infrastructure.Tests.OpenLibrary;

public sealed class OpenLibraryClientTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Structured_search_sends_the_right_request_and_maps_the_results()
    {
        var network = new FakeHttpHandler(_ => Fixture("search_title-hobbit_author-tolkien"));
        var catalog = OpenLibraryHost.Create(network);

        var works = await catalog.SearchAsync(new CatalogSearch(Title: "hobbit", Author: "tolkien"), _ct);

        var request = Assert.Single(network.Requests);
        Assert.Equal("/search.json", request.RequestUri!.AbsolutePath);
        Assert.Contains("title=hobbit&author=tolkien", request.RequestUri.Query);
        Assert.Contains("fields=key%2Ctitle%2Csubtitle%2Cauthor_key%2Cauthor_name%2Cfirst_publish_year%2Ccover_i%2Cedition_count", request.RequestUri.Query);
        Assert.Contains("limit=20", request.RequestUri.Query);
        Assert.Contains("tester@example.com", request.Headers.UserAgent.ToString());

        // Records compare lists by reference, so authors are checked separately.
        Assert.Equal(new CatalogWork("OL27482W", "The Hobbit", null, works[0].Authors, 1937, 482, 14627509), works[0]);
        Assert.Equal([new CatalogAuthor("OL26320A", "J.R.R. Tolkien")], works[0].Authors);
        Assert.Equal(["Charles Dixon", "Sean Deming", "J.R.R. Tolkien"], works[1].Authors.Select(a => a.Name));
    }

    [Fact]
    public async Task Keyword_and_author_searches_encode_their_parameters()
    {
        var network = new FakeHttpHandler(_ => Fixture("search_q-dickens"));
        var catalog = OpenLibraryHost.Create(network);

        await catalog.SearchAsync(new CatalogSearch(Query: "tale two cities"), _ct);
        await catalog.SearchAsync(new CatalogSearch(Author: "dickens", Sort: CatalogSort.Editions), _ct);

        Assert.Contains("q=tale%20two%20cities", network.Requests[0].RequestUri!.Query);
        Assert.Contains("author=dickens&sort=editions", network.Requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task Work_record_fills_gaps_and_a_missing_work_is_null()
    {
        var network = new FakeHttpHandler(request => request.RequestUri!.AbsolutePath == "/works/OL27482W.json"
            ? Fixture("work_OL27482W")
            : new HttpResponseMessage(HttpStatusCode.NotFound));
        var catalog = OpenLibraryHost.Create(network);

        Assert.Equal(new CatalogWorkDetails("OL27482W", null, 1938, 14627509), await catalog.GetWorkAsync("OL27482W", _ct));
        Assert.Null(await catalog.GetWorkAsync("OL0W", _ct));
    }

    [Fact]
    public async Task Edition_roles_come_from_structured_contributors()
    {
        var catalog = OpenLibraryHost.Create(new FakeHttpHandler(_ => Fixture("editions_OL219602W")));

        var contributors = await catalog.GetEditionContributorsAsync("OL219602W", _ct);

        Assert.Equal(
            [new EditionContributor("David Wenzel", "Illustrator"), new("Charles Dixon", "Adaptation"), new("Sean Deming", "Adaptation")],
            contributors);
    }

    [Fact]
    public async Task By_statements_in_other_languages_yield_no_guessed_roles()
    {
        // This work's only "by" statement is "Charles Dickens ; Ralph Mowat gai xie ; Yang Xueyi yi ; ...".
        var catalog = OpenLibraryHost.Create(new FakeHttpHandler(_ => Fixture("editions_OL14926865W")));

        Assert.Empty(await catalog.GetEditionContributorsAsync("OL14926865W", _ct));
    }

    [Fact]
    public async Task Identical_requests_are_answered_from_the_cache()
    {
        var network = new FakeHttpHandler(_ => Fixture("search_q-dickens"));
        var catalog = OpenLibraryHost.Create(network);

        await catalog.SearchAsync(new CatalogSearch(Query: "dickens"), _ct);
        await catalog.SearchAsync(new CatalogSearch(Query: "dickens"), _ct);

        Assert.Single(network.Requests);
    }

    [Fact]
    public async Task A_server_error_is_retried_once_then_reported_as_unavailable()
    {
        var network = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var catalog = OpenLibraryHost.Create(network);

        await Assert.ThrowsAsync<CatalogUnavailableException>(() => catalog.SearchAsync(new CatalogSearch(Query: "x"), _ct));
        Assert.Equal(2, network.Requests.Count);
    }

    [Fact]
    public async Task Network_failures_and_unreadable_json_are_reported_as_unavailable()
    {
        var offline = OpenLibraryHost.Create(new FakeHttpHandler(_ => throw new HttpRequestException("no route to host")));
        var garbage = OpenLibraryHost.Create(new FakeHttpHandler(_ => Json("<html>maintenance</html>")));

        await Assert.ThrowsAsync<CatalogUnavailableException>(() => offline.SearchAsync(new CatalogSearch(Query: "x"), _ct));
        await Assert.ThrowsAsync<CatalogUnavailableException>(() => garbage.SearchAsync(new CatalogSearch(Query: "x"), _ct));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task Cancellation_by_the_caller_is_not_an_outage()
    {
        var catalog = OpenLibraryHost.Create(new FakeHttpHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_ct);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.SearchAsync(new CatalogSearch(Query: "x"), cancel.Token));
    }

    [Fact]
    [Trait(TestCategories.Key, TestCategories.Timing)]
    public async Task Requests_are_spaced_out_by_the_shared_rate_limit()
    {
        var network = new FakeHttpHandler(_ => Fixture("search_q-dickens"));
        var catalog = OpenLibraryHost.Create(network, requestsPerSecond: 5); // one request every 200 ms

        var clock = Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(i => catalog.SearchAsync(new CatalogSearch(Query: $"q{i}"), _ct)));

        Assert.Equal(4, network.Requests.Count);
        Assert.True(clock.ElapsedMilliseconds >= 550, $"4 requests at 5/s took only {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void User_agent_identifies_the_app_with_or_without_a_contact()
    {
        Assert.Equal("FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework)", DependencyInjection.UserAgent(null));
        Assert.EndsWith("; me@example.com)", DependencyInjection.UserAgent(" me@example.com "));
    }
}
