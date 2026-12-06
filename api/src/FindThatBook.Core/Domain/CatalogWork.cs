namespace FindThatBook.Core.Domain;

/// <summary>An author as listed on a work record.</summary>
/// <param name="Key">Open Library author key, e.g. "OL26320A".</param>
/// <param name="Name">Display name, e.g. "J.R.R. Tolkien".</param>
public sealed record CatalogAuthor(string Key, string Name);

/// <summary>
/// A candidate work from the catalog (Open Library), with the fields matching needs.
/// Authors are everyone listed on the work: the primary author and any contributors, without roles.
/// </summary>
/// <param name="WorkKey">Open Library work key, e.g. "OL27482W".</param>
/// <param name="Title">Title as catalogued, e.g. "The Hobbit" or "A Tale of Two Cities [adaptation]".</param>
/// <param name="Subtitle">Subtitle, when the catalog has one.</param>
/// <param name="Authors">Everyone listed as an author, in catalog order.</param>
/// <param name="FirstPublishYear">Year of first publication, when known.</param>
/// <param name="EditionCount">Number of editions. Used as a popularity signal.</param>
/// <param name="CoverId">Open Library cover id, when there is a cover.</param>
public sealed record CatalogWork(
    string WorkKey,
    string Title,
    string? Subtitle,
    IReadOnlyList<CatalogAuthor> Authors,
    int? FirstPublishYear,
    int EditionCount,
    long? CoverId);

/// <summary>A person named on an edition with their role, e.g. ("Charles Dixon", "Adaptation").</summary>
public sealed record EditionContributor(string Name, string Role);
