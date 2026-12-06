using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Matching;

public enum TitleMatch
{
    /// <summary>The query had no title words.</summary>
    NotGiven,
    Exact,
    Near,
    None,
}

public enum AuthorMatch
{
    /// <summary>The query had no author words.</summary>
    NotGiven,
    Primary,
    Contributor,

    /// <summary>The query named someone who isn't credited on this work.</summary>
    Conflict,
}

/// <summary>
/// Everything known about why a work matched: the grounded facts explanations are written from,
/// whether by the template writer or by Gemini.
/// </summary>
public sealed record MatchFacts(
    MatchTier Tier,
    HypothesisKind HypothesisKind,
    TitleMatch TitleMatch,
    AuthorMatch AuthorMatch,
    string? QueryTitle,
    string? QueryAuthor,
    string? MatchedPerson,
    string? MatchedPersonRole,
    IReadOnlyList<string> PrimaryAuthors,
    IReadOnlyList<Contributor> Contributors,
    int? FirstPublishYear,
    int? QueryYear,
    bool YearMatched,
    WorkVariant Variant,
    int EditionCount,
    int MergedDuplicateRecords,
    IReadOnlyList<string> UnmatchedTerms);

/// <summary>A ranked result: the work, its resolved authors, why it matched, and a one-sentence explanation.</summary>
public sealed record RankedBook(
    CatalogWork Work,
    IReadOnlyList<CatalogAuthor> PrimaryAuthors,
    IReadOnlyList<Contributor> Contributors,
    MatchFacts Facts,
    string Explanation)
{
    public MatchTier Tier => Facts.Tier;
}
