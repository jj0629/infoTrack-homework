using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;

namespace FindThatBook.Core.Ports;

/// <summary>Turns raw queries into hypotheses (Gemini). Takes several queries so a batch costs one call.</summary>
public interface IQueryExtractor
{
    /// <returns>One list of hypotheses per query, in the same order. A list may be empty (e.g. not about a book).</returns>
    /// <exception cref="AiUnavailableException">No key, rate limited, timed out, or an unusable answer.</exception>
    Task<IReadOnlyList<IReadOnlyList<QueryHypothesis>>> ExtractAsync(IReadOnlyList<string> queries, CancellationToken cancellationToken);
}

/// <summary>One candidate to explain: an id the answer must echo back, the user's query, and the facts.</summary>
public sealed record ExplanationRequest(string Id, string Query, string Title, MatchFacts Facts);

/// <summary>
/// Explanations by candidate id (missing ids fall back to templates), and, when re-ranking was asked
/// for, the ids in the order the AI prefers. Core only lets that order apply within a tier.
/// </summary>
public sealed record ExplanationResult(IReadOnlyDictionary<string, string> Explanations, IReadOnlyList<string>? PreferredOrder);

/// <summary>Writes "why this book" sentences from match facts (Gemini), optionally re-ranking.</summary>
public interface IExplanationWriter
{
    /// <exception cref="AiUnavailableException">No key, rate limited, timed out, or an unusable answer.</exception>
    Task<ExplanationResult> ExplainAsync(IReadOnlyList<ExplanationRequest> candidates, bool rerank, CancellationToken cancellationToken);
}

/// <summary>The AI step can't be used right now. Never fatal: Core falls back to its own parser and templates.</summary>
public sealed class AiUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
