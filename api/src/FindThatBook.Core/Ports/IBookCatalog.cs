using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Ports;

public enum CatalogSort
{
    /// <summary>The catalog's own relevance order.</summary>
    Relevance,

    /// <summary>Most editions first: an author's most widely published works.</summary>
    Editions,
}

/// <summary>
/// One catalog search. Set <see cref="Title"/> and/or <see cref="Author"/> for a structured search,
/// or <see cref="Query"/> for a plain keyword search.
/// </summary>
public sealed record CatalogSearch(
    string? Title = null,
    string? Author = null,
    string? Query = null,
    CatalogSort Sort = CatalogSort.Relevance);

/// <summary>Extra details from a work record, used only to fill gaps in search results.</summary>
public sealed record CatalogWorkDetails(string WorkKey, string? Subtitle, int? FirstPublishYear, long? CoverId);

/// <summary>A book catalog (Open Library). Core asks; Infrastructure answers.</summary>
public interface IBookCatalog
{
    /// <exception cref="CatalogUnavailableException">The catalog couldn't be reached or answered with an error.</exception>
    Task<IReadOnlyList<CatalogWork>> SearchAsync(CatalogSearch search, CancellationToken cancellationToken);

    /// <summary>Returns null when the work doesn't exist.</summary>
    /// <exception cref="CatalogUnavailableException">The catalog couldn't be reached or answered with an error.</exception>
    Task<CatalogWorkDetails?> GetWorkAsync(string workKey, CancellationToken cancellationToken);

    /// <summary>People credited on the work's editions, with roles. Empty when there are none or the work doesn't exist.</summary>
    /// <exception cref="CatalogUnavailableException">The catalog couldn't be reached or answered with an error.</exception>
    Task<IReadOnlyList<EditionContributor>> GetEditionContributorsAsync(string workKey, CancellationToken cancellationToken);
}

/// <summary>The catalog is down, slow, rate-limiting us or returning errors. The API turns this into a 503.</summary>
public sealed class CatalogUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
