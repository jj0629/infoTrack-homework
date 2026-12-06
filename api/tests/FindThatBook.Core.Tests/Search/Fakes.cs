using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;
using static FindThatBook.Core.Tests.Fixtures.OpenLibraryFixtures;

namespace FindThatBook.Core.Tests.Search;

/// <summary>A catalog backed by recorded fixtures: each search maps to a fixture name (unknown searches return nothing).</summary>
public sealed class FakeCatalog(Dictionary<CatalogSearch, string> searches) : IBookCatalog
{
    public List<CatalogSearch> Searches { get; } = [];
    public List<string> RoleRequests { get; } = [];
    public TimeSpan Delay { get; init; }
    public bool Down { get; init; }
    public Dictionary<string, CatalogWorkDetails> Details { get; } = [];

    public async Task<IReadOnlyList<CatalogWork>> SearchAsync(CatalogSearch search, CancellationToken cancellationToken)
    {
        lock (Searches)
        {
            Searches.Add(search);
        }

        await Task.Delay(Delay, cancellationToken);
        return Down ? throw new CatalogUnavailableException("down") : searches.TryGetValue(search, out var fixture) ? Works(fixture) : [];
    }

    public Task<CatalogWorkDetails?> GetWorkAsync(string workKey, CancellationToken cancellationToken) =>
        Task.FromResult(Details.GetValueOrDefault(workKey));

    public Task<IReadOnlyList<EditionContributor>> GetEditionContributorsAsync(string workKey, CancellationToken cancellationToken)
    {
        lock (RoleRequests)
        {
            RoleRequests.Add(workKey);
        }

        return Task.FromResult(workKey == "OL219602W" ? Roles(workKey)[workKey] : (IReadOnlyList<EditionContributor>)[]);
    }
}

/// <summary>An extractor that returns fixed hypotheses, fails, or is slow.</summary>
public sealed class FakeExtractor(params QueryHypothesis[] hypotheses) : IQueryExtractor
{
    public bool Unavailable { get; init; }
    public TimeSpan Delay { get; init; }

    public async Task<IReadOnlyList<IReadOnlyList<QueryHypothesis>>> ExtractAsync(IReadOnlyList<string> queries, CancellationToken cancellationToken)
    {
        await Task.Delay(Delay, cancellationToken);
        return Unavailable ? throw new AiUnavailableException("no key") : [hypotheses];
    }
}

/// <summary>A writer that explains every candidate as "AI: {title}", optionally skipping some or reordering.</summary>
public sealed class FakeWriter : IExplanationWriter
{
    public bool Unavailable { get; init; }
    public HashSet<string> Skip { get; init; } = [];
    public Func<IReadOnlyList<ExplanationRequest>, IReadOnlyList<string>>? Order { get; init; }
    public List<ExplanationRequest> Received { get; } = [];

    public Task<ExplanationResult> ExplainAsync(IReadOnlyList<ExplanationRequest> candidates, bool rerank, CancellationToken cancellationToken)
    {
        if (Unavailable)
        {
            throw new AiUnavailableException("rate limited");
        }

        Received.AddRange(candidates);
        var explanations = candidates.Where(c => !Skip.Contains(c.Id)).ToDictionary(c => c.Id, c => $"AI: {c.Title}");
        return Task.FromResult(new ExplanationResult(explanations, rerank ? Order?.Invoke(candidates) : null));
    }
}
