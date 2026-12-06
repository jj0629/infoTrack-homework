using System.Diagnostics;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Parsing;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Logging;

namespace FindThatBook.Core.Search;

/// <summary>
/// Runs one search end to end within a time budget: understand → search → rank → refine → explain.
/// Every AI step and every optional step degrades instead of failing; only "no catalog results in
/// time" (504) or "catalog down" (503) fail the request.
/// </summary>
public sealed partial class BookSearchService(
    IBookCatalog catalog,
    IQueryExtractor extractor,
    IExplanationWriter writer,
    SearchSettings settings,
    TimeProvider time,
    ILogger<BookSearchService> logger)
{
    public async Task<SearchOutcome> SearchAsync(string query, bool rerank, CancellationToken cancellationToken)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(settings.TotalBudget);
        var started = time.GetTimestamp();
        TimeSpan Remaining() => settings.TotalBudget - time.GetElapsedTime(started);

        var steps = new Dictionary<string, long>();
        var stepClock = Stopwatch.StartNew();
        void Step(string name)
        {
            steps[name] = stepClock.ElapsedMilliseconds;
            stepClock.Restart();
        }

        try
        {
            // 1. Understand the query (Gemini, else the fallback parser).
            var (hypotheses, understoodByAi) = await UnderstandAsync(query, Min(settings.ExtractBudget, Remaining()), budget.Token);
            Step("understand");

            // 2. Search: the best structured guess and the raw keywords, in parallel.
            var works = new List<CatalogWork>();
            var searched = new HashSet<CatalogSearch>();
            works.AddRange(await SearchAllAsync(FirstRound(query, hypotheses), searched, budget.Token));
            var ranked = BookMatcher.Rank(hypotheses, works, null, settings.MaxResults);

            // 2b. Nothing convincing (tier 3 or better)? Try the other hypotheses and broader searches.
            if (!ranked.Any(r => r.Tier <= MatchTier.NearTitle) && Remaining() >= settings.MinTimeForRefinement)
            {
                works.AddRange(await TrySearchAllAsync(SecondRound(hypotheses), searched, Remaining() - settings.MinTimeForExplain, budget.Token));
                ranked = BookMatcher.Rank(hypotheses, works, null, settings.MaxResults);
            }

            Step("search");

            // 3. Refine the top results: contributor roles and missing years/covers, then rank again.
            var roles = new Dictionary<string, IReadOnlyList<EditionContributor>>();
            if (ranked.Count > 0 && Remaining() >= settings.MinTimeForRefinement)
            {
                await RefineAsync(ranked, works, roles, Remaining() - settings.MinTimeForExplain, budget.Token);
                ranked = BookMatcher.Rank(hypotheses, works, roles, settings.MaxResults);
            }

            Step("refine");

            // 4. Explain (Gemini, else the templates already on each result), re-ranking within tiers if asked.
            var (results, explainedByAi, reranked) = await ExplainAsync(query, ranked, rerank, Remaining(), budget.Token);
            Step("explain");

            var outcome = new SearchOutcome(query, hypotheses, results, understoodByAi && explainedByAi, reranked, steps);
            LogCompleted(query.Length, results.Count, outcome.AiAssisted, reranked, (long)time.GetElapsedTime(started).TotalMilliseconds,
                string.Join(", ", steps.Select(s => $"{s.Key} {s.Value} ms")));
            return outcome;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && budget.IsCancellationRequested)
        {
            LogTimedOut(query.Length, (long)settings.TotalBudget.TotalMilliseconds, string.Join(", ", steps.Select(s => $"{s.Key} {s.Value} ms")));
            throw new SearchTimedOutException("The search took too long. Please try again.", ex);
        }
    }

    private async Task<(IReadOnlyList<QueryHypothesis> Hypotheses, bool ByAi)> UnderstandAsync(string query, TimeSpan limit, CancellationToken token)
    {
        try
        {
            var extracted = await WithTimeout(ct => extractor.ExtractAsync([query], ct), limit, token);
            var hypotheses = HypothesisGuard.Enforce(query, extracted.FirstOrDefault() ?? []);
            if (hypotheses.Count > 0)
            {
                return (hypotheses, true);
            }

            // Gemini answered but found nothing usable: still search, with the fallback reading.
            return ([FallbackQueryParser.Parse(query)], true);
        }
        catch (Exception ex) when (ex is AiUnavailableException || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            LogFallback("understand", ex.Message);
            return ([FallbackQueryParser.Parse(query)], false);
        }
    }

    /// <summary>The raw keywords, plus a structured search from the best hypothesis that names a title or author.</summary>
    internal static IEnumerable<CatalogSearch> FirstRound(string query, IReadOnlyList<QueryHypothesis> hypotheses)
    {
        if (hypotheses.FirstOrDefault(Structured) is { } best)
        {
            yield return new CatalogSearch(Title: best.Title, Author: best.Author);
        }

        yield return new CatalogSearch(Query: query);
    }

    /// <summary>Every other hypothesis (inferred last, as given), title-only retries, and each author's most-published works.</summary>
    internal static IEnumerable<CatalogSearch> SecondRound(IReadOnlyList<QueryHypothesis> hypotheses)
    {
        foreach (var h in hypotheses.Where(Structured))
        {
            yield return new CatalogSearch(Title: h.Title, Author: h.Author);
            if (h.Title is not null && h.Author is not null)
            {
                yield return new CatalogSearch(Title: h.Title);
            }

            if (h.Author is not null)
            {
                yield return new CatalogSearch(Author: h.Author, Sort: CatalogSort.Editions);
            }
        }
    }

    private static bool Structured(QueryHypothesis h) => h.Title is not null || h.Author is not null;

    /// <summary>Runs the searches not already run, in parallel. A catalog failure fails the search (no candidates without it).</summary>
    private async Task<IEnumerable<CatalogWork>> SearchAllAsync(IEnumerable<CatalogSearch> searches, HashSet<CatalogSearch> searched, CancellationToken token)
    {
        var pending = searches.Where(searched.Add).Select(s => catalog.SearchAsync(s, token));
        return (await Task.WhenAll(pending)).SelectMany(w => w);
    }

    /// <summary>
    /// As <see cref="SearchAllAsync"/>, but optional: on failure or when its deadline passes, the
    /// search continues with what the first round found.
    /// </summary>
    private async Task<IEnumerable<CatalogWork>> TrySearchAllAsync(
        IEnumerable<CatalogSearch> searches, HashSet<CatalogSearch> searched, TimeSpan limit, CancellationToken token)
    {
        try
        {
            return await WithTimeout(ct => SearchAllAsync(searches, searched, ct), limit, token);
        }
        catch (Exception ex) when (ex is CatalogUnavailableException || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            LogFallback("second search round", ex.Message);
            return [];
        }
    }

    /// <summary>
    /// For the top results: edition roles for works with several people listed, and the work record
    /// for any missing year or cover. Optional, so failures are ignored.
    /// </summary>
    private async Task RefineAsync(
        IReadOnlyList<RankedBook> top, List<CatalogWork> works, Dictionary<string, IReadOnlyList<EditionContributor>> roles, TimeSpan limit, CancellationToken token)
    {
        using var step = CancellationTokenSource.CreateLinkedTokenSource(token);
        step.CancelAfter(limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
        var roleTasks = top.Where(r => r.Work.Authors.Count > 1)
            .Select(async r => (r.Work.WorkKey, Roles: await catalog.GetEditionContributorsAsync(r.Work.WorkKey, step.Token)));
        var gapTasks = top.Where(r => r.Work.FirstPublishYear is null || r.Work.CoverId is null)
            .Select(r => catalog.GetWorkAsync(r.Work.WorkKey, step.Token));

        try
        {
            foreach (var (key, found) in await Task.WhenAll(roleTasks))
            {
                roles[key] = found;
            }

            foreach (var details in (await Task.WhenAll(gapTasks)).OfType<CatalogWorkDetails>())
            {
                var index = works.FindIndex(w => w.WorkKey == details.WorkKey);
                works[index] = works[index] with
                {
                    FirstPublishYear = works[index].FirstPublishYear ?? details.FirstPublishYear,
                    CoverId = works[index].CoverId ?? details.CoverId,
                    Subtitle = works[index].Subtitle ?? details.Subtitle,
                };
            }
        }
        catch (Exception ex) when (ex is CatalogUnavailableException || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            LogFallback("refine", ex.Message);
        }
    }

    private async Task<(IReadOnlyList<RankedBook> Results, bool ByAi, bool Reranked)> ExplainAsync(
        string query, IReadOnlyList<RankedBook> ranked, bool rerank, TimeSpan remaining, CancellationToken token)
    {
        if (ranked.Count == 0)
        {
            return (ranked, true, false);
        }

        if (remaining < settings.MinTimeForExplain)
        {
            LogFallback("explain", "not enough time left");
            return (ranked, false, false);
        }

        var requests = ranked.Select((r, i) => new ExplanationRequest(Id(i), query, r.Work.Title, r.Facts)).ToList();
        try
        {
            var answer = await WithTimeout(ct => writer.ExplainAsync(requests, rerank, ct), Min(settings.ExplainBudget, remaining), token);
            var explained = ranked
                .Select((r, i) => answer.Explanations.TryGetValue(Id(i), out var text) ? r with { Explanation = text } : r)
                .ToList();
            var allByAi = requests.All(r => answer.Explanations.ContainsKey(r.Id));

            if (rerank && answer.PreferredOrder is { Count: > 0 } order)
            {
                return (WithinTiers(explained, order), allByAi, true);
            }

            return (explained, allByAi, false);
        }
        catch (Exception ex) when (ex is AiUnavailableException || (ex is OperationCanceledException && !token.IsCancellationRequested))
        {
            LogFallback("explain", ex.Message);
            return (ranked, false, false);
        }
    }

    /// <summary>
    /// Applies the AI's preferred order only within each tier: results are sorted by tier first, then by
    /// the AI's position (anything it left out keeps its place after the ones it ordered).
    /// </summary>
    internal static IReadOnlyList<RankedBook> WithinTiers(IReadOnlyList<RankedBook> results, IReadOnlyList<string> preferredIds)
    {
        var positions = preferredIds.Select((id, position) => (id, position)).DistinctBy(x => x.id).ToDictionary(x => x.id, x => x.position);
        int Position(int index) => positions.GetValueOrDefault(Id(index), int.MaxValue);

        return [.. results
            .Select((result, index) => (result, index))
            .OrderBy(x => x.result.Tier)
            .ThenBy(x => Position(x.index))
            .ThenBy(x => x.index)
            .Select(x => x.result)];
    }

    internal static string Id(int index) => "r" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static async Task<T> WithTimeout<T>(Func<CancellationToken, Task<T>> action, TimeSpan limit, CancellationToken token)
    {
        using var step = CancellationTokenSource.CreateLinkedTokenSource(token);
        step.CancelAfter(limit > TimeSpan.Zero ? limit : TimeSpan.Zero);
        return await action(step.Token);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Search done: {QueryLength}-character query, {ResultCount} results, AI assisted {AiAssisted}, re-ranked {Reranked}, {TotalMs} ms ({Steps})")]
    private partial void LogCompleted(int queryLength, int resultCount, bool aiAssisted, bool reranked, long totalMs, string steps);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Search step '{Step}' fell back: {Reason}")]
    private partial void LogFallback(string step, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Search timed out: {QueryLength}-character query, budget {BudgetMs} ms ({Steps})")]
    private partial void LogTimedOut(int queryLength, long budgetMs, string steps);
}
