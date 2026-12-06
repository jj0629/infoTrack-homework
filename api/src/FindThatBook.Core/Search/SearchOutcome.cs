using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;

namespace FindThatBook.Core.Search;

/// <summary>
/// The result of one search.
/// </summary>
/// <param name="Query">The query as searched (sanitized).</param>
/// <param name="Interpretation">The hypotheses used: Gemini's, or the fallback parser's.</param>
/// <param name="Results">Up to the maximum, best first, each with an explanation.</param>
/// <param name="AiAssisted">True only if Gemini both understood the query and wrote every explanation.</param>
/// <param name="Reranked">True if the user asked for AI re-ranking and it was applied.</param>
/// <param name="Steps">How long each step took, for logs and diagnosis.</param>
public sealed record SearchOutcome(
    string Query,
    IReadOnlyList<QueryHypothesis> Interpretation,
    IReadOnlyList<RankedBook> Results,
    bool AiAssisted,
    bool Reranked,
    IReadOnlyDictionary<string, long> Steps);
