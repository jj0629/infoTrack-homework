namespace FindThatBook.Infrastructure.OpenLibrary;

// The parts of Open Library's JSON we read. Property names map from snake_case (see OpenLibraryClient.Json).
// Every field is nullable: the catalog is user-edited and any field can be missing.

internal sealed record SearchResponse(int? NumFound, IReadOnlyList<SearchDoc>? Docs);

internal sealed record SearchDoc(
    string? Key,
    string? Title,
    string? Subtitle,
    IReadOnlyList<string>? AuthorKey,
    IReadOnlyList<string>? AuthorName,
    int? FirstPublishYear,
    long? CoverI,
    int? EditionCount);

internal sealed record WorkRecord(string? Key, string? Title, string? Subtitle, string? FirstPublishDate, IReadOnlyList<long>? Covers);

internal sealed record EditionsResponse(IReadOnlyList<EditionRecord>? Entries);

internal sealed record EditionRecord(IReadOnlyList<EditionContributorRecord>? Contributors, string? ByStatement);

internal sealed record EditionContributorRecord(string? Role, string? Name);
