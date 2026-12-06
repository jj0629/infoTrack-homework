using System.Text.RegularExpressions;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Search;

namespace FindThatBook.Api.Contracts;

// The JSON the frontend receives (property names become snake_case globally).
// The first four result fields match the brief's sample exactly; the rest are additions.

/// <summary>GET /api/books/search</summary>
public sealed record SearchResponse(
    string Query,
    bool AiAssisted,
    bool Reranked,
    bool BestMatch,
    IReadOnlyList<InterpretationDto> Interpretation,
    IReadOnlyList<BookResultDto> Results);

/// <summary>How the query was read: one entry per hypothesis used.</summary>
public sealed record InterpretationDto(
    string? Title,
    string? Author,
    int? Year,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> FreeTerms,
    HypothesisKind Source);

public sealed record BookResultDto(
    string Title,
    string Author,
    int? FirstPublishYear,
    string Explanation,
    string? Subtitle,
    MatchTier MatchTier,
    int Tier,
    IReadOnlyList<AuthorDto> PrimaryAuthors,
    IReadOnlyList<ContributorDto> Contributors,
    string WorkKey,
    string? OpenLibraryUrl,
    string? CoverUrl);

public sealed record AuthorDto(string Name, string Key);

public sealed record ContributorDto(string Name, string? Role);

public static partial class SearchMapping
{
    public static SearchResponse ToResponse(SearchOutcome outcome) => new(
        outcome.Query,
        outcome.AiAssisted,
        outcome.Reranked,
        outcome.Results.Count > 0 && outcome.Results[0].Tier <= MatchTier.ExactTitleContributor,
        [.. outcome.Interpretation.Select(h => new InterpretationDto(h.Title, h.Author, h.Year, h.EditionKeywords, h.FreeTerms, h.Kind))],
        [.. outcome.Results.Select(ToResult)]);

    private static BookResultDto ToResult(RankedBook book) => new(
        book.Work.Title,
        string.Join(", ", book.PrimaryAuthors.Select(a => a.Name)),
        book.Work.FirstPublishYear,
        book.Explanation,
        book.Work.Subtitle,
        book.Tier,
        (int)book.Tier,
        [.. book.PrimaryAuthors.Select(a => new AuthorDto(a.Name, a.Key))],
        [.. book.Contributors.Select(c => new ContributorDto(c.Name, c.Role))],
        book.Work.WorkKey,
        IsWorkKey(book.Work.WorkKey) ? $"https://openlibrary.org/works/{book.Work.WorkKey}" : null,
        book.Work.CoverId is > 0 and var cover ? $"https://covers.openlibrary.org/b/id/{cover}-M.jpg" : null);

    /// <summary>Links are only built from keys that look like Open Library work keys, never from arbitrary text.</summary>
    public static bool IsWorkKey(string key) => WorkKeyPattern().IsMatch(key);

    [GeneratedRegex(@"^OL\d+W$")]
    private static partial Regex WorkKeyPattern();
}
