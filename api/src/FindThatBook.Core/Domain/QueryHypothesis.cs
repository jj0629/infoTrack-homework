namespace FindThatBook.Core.Domain;

/// <summary>Where a hypothesis came from.</summary>
public enum HypothesisKind
{
    /// <summary>Built only from words the user typed (classified, typo-fixed at most).</summary>
    Literal,

    /// <summary>Gemini's guess at a title the user didn't type, e.g. from a character name. Ranked after literal ones.</summary>
    Inferred,
}

/// <summary>
/// One interpretation of the user's query: what the title, author and year might be.
/// Produced by Gemini (up to three, best first) or by the fallback parser.
/// </summary>
/// <param name="Title">Title words, if any were identified.</param>
/// <param name="Author">Author name words, if any were identified.</param>
/// <param name="Year">A publication year mentioned in the query.</param>
/// <param name="EditionKeywords">Edition descriptors such as "illustrated" or "deluxe". Results are works, not editions, so these never affect matching.</param>
/// <param name="FreeTerms">Words not yet classified as title or author. The matcher works out, per candidate, which ones match its title or authors. Used by the fallback parser.</param>
/// <param name="Kind">Literal or inferred.</param>
public sealed record QueryHypothesis(
    string? Title,
    string? Author,
    int? Year,
    IReadOnlyList<string> EditionKeywords,
    IReadOnlyList<string> FreeTerms,
    HypothesisKind Kind);
