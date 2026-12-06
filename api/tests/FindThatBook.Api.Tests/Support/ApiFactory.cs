using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Ports;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FindThatBook.Api.Tests.Support;

/// <summary>
/// The real app, in memory, with the outside world (Open Library, Gemini, status probes) replaced by
/// stubs the test controls. Runs as "Testing", so no user-secrets. Extra settings go through <see cref="Settings"/>.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public StubCatalog Catalog { get; } = new();
    public StubAi Ai { get; } = new();
    public Dictionary<string, DependencyState> Probes { get; } = new() { ["gemini"] = DependencyState.NotConfigured, ["open_library"] = DependencyState.Live };
    public int ProbeCalls;
    public Dictionary<string, string?> Settings { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development": that loads user-secrets, so a developer's real Gemini key would leak into
        // the tests and results would depend on whose machine runs them.
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IBookCatalog>();
            services.RemoveAll<IQueryExtractor>();
            services.RemoveAll<IExplanationWriter>();
            services.RemoveAll<IDependencyProbe>();
            services.AddSingleton<IBookCatalog>(Catalog);
            services.AddSingleton<IQueryExtractor>(Ai);
            services.AddSingleton<IExplanationWriter>(Ai);
            foreach (var name in Probes.Keys)
            {
                services.AddSingleton<IDependencyProbe>(new StubProbe(name, this));
            }
        });
    }

    private sealed class StubProbe(string name, ApiFactory factory) : IDependencyProbe
    {
        public string Name => name;

        public Task<DependencyState> CheckAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref factory.ProbeCalls);
            return Task.FromResult(factory.Probes[name]);
        }
    }
}

/// <summary>A catalog with The Hobbit and its graphic-novel adaptation; can be down, slow or empty.</summary>
public sealed class StubCatalog : IBookCatalog
{
    public bool Down { get; set; }
    public bool Empty { get; set; }
    public TimeSpan Delay { get; set; }

    public static readonly CatalogAuthor Tolkien = new("OL26320A", "J.R.R. Tolkien");

    public async Task<IReadOnlyList<CatalogWork>> SearchAsync(CatalogSearch search, CancellationToken cancellationToken)
    {
        await Task.Delay(Delay, cancellationToken);
        if (Down)
        {
            throw new CatalogUnavailableException("down");
        }

        return Empty ? [] :
        [
            new("OL27482W", "The Hobbit", null, [Tolkien], 1937, 482, 14627509),
            new("OL219602W", "The Hobbit", null, [new("OL2453782A", "Charles Dixon"), Tolkien], 1990, 10, null),
        ];
    }

    public Task<CatalogWorkDetails?> GetWorkAsync(string workKey, CancellationToken cancellationToken) =>
        Task.FromResult<CatalogWorkDetails?>(null);

    public Task<IReadOnlyList<EditionContributor>> GetEditionContributorsAsync(string workKey, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EditionContributor>>(workKey == "OL219602W" ? [new("Charles Dixon", "Adaptation")] : []);
}

/// <summary>Gemini stand-in. Unavailable by default (like running without a key); set Working to answer.</summary>
public sealed class StubAi : IQueryExtractor, IExplanationWriter
{
    public bool Working { get; set; }
    public bool? LastRerank { get; private set; }

    public Task<IReadOnlyList<IReadOnlyList<QueryHypothesis>>> ExtractAsync(IReadOnlyList<string> queries, CancellationToken cancellationToken) =>
        Working
            ? Task.FromResult<IReadOnlyList<IReadOnlyList<QueryHypothesis>>>([[new QueryHypothesis("hobbit", "tolkien", null, [], [], HypothesisKind.Literal)]])
            : throw new AiUnavailableException("no key");

    public Task<ExplanationResult> ExplainAsync(IReadOnlyList<ExplanationRequest> candidates, bool rerank, CancellationToken cancellationToken)
    {
        LastRerank = rerank;
        return Working
            ? Task.FromResult(new ExplanationResult(candidates.ToDictionary(c => c.Id, c => $"AI explains {c.Title}."), rerank ? [.. candidates.Select(c => c.Id).Reverse()] : null))
            : throw new AiUnavailableException("no key");
    }
}
