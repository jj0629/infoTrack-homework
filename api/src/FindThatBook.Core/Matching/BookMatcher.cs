using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Matching;

/// <summary>
/// Ranks candidate works against the query's hypotheses. Pure and deterministic: the same input
/// always gives the same order, which is what makes the ranking testable and explainable.
/// </summary>
public static class BookMatcher
{
    public const int DefaultMaxResults = 5;

    public static IReadOnlyList<RankedBook> Rank(
        IReadOnlyList<QueryHypothesis> hypotheses,
        IEnumerable<CatalogWork> works,
        IReadOnlyDictionary<string, IReadOnlyList<EditionContributor>>? editionContributors = null,
        int maxResults = DefaultMaxResults)
    {
        var resolved = WorkResolver.Resolve(works, editionContributors);

        var matches =
            from work in resolved
            let best = BestMatch(work, hypotheses)
            where best is not null
            select (Work: work, Facts: best);

        return [.. matches
            .OrderBy(m => m.Facts.Tier)                                   // 1. tier
            .ThenBy(m => m.Facts.HypothesisKind)                          // 2. literal before inferred
            .ThenByDescending(m => m.Facts.YearMatched)                   // 3. matching year
            .ThenBy(m => m.Facts.Variant != WorkVariant.None)             // 4. collections, adaptations, study guides last
            .ThenByDescending(m => m.Facts.EditionCount)                  // 5. most widely published
            .ThenBy(m => m.Work.Work.WorkKey, StringComparer.Ordinal)     // stable tie-break
            .Take(maxResults)
            .Select(m => new RankedBook(
                m.Work.Work,
                m.Work.PrimaryAuthors,
                m.Work.Contributors,
                m.Facts,
                TemplateExplainer.Explain(m.Facts)))];
    }

    /// <summary>The strongest classification of a work across all hypotheses (literal wins a tie).</summary>
    private static MatchFacts? BestMatch(ResolvedWork work, IReadOnlyList<QueryHypothesis> hypotheses) =>
        hypotheses
            .Select(h => TierClassifier.Classify(work, h))
            .OfType<MatchFacts>()
            .OrderBy(f => f.Tier)
            .ThenBy(f => f.HypothesisKind)
            .FirstOrDefault();
}
