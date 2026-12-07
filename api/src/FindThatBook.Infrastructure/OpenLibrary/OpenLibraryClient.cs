using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.OpenLibrary;

/// <summary>
/// Open Library as an <see cref="IBookCatalog"/>. Rate limiting, timeouts, retry and the circuit
/// breaker are handlers on the HttpClient (see <see cref="DependencyInjection"/>); this class builds
/// requests, caches responses, maps JSON, and turns every failure into <see cref="CatalogUnavailableException"/>.
/// </summary>
public sealed partial class OpenLibraryClient(
    HttpClient http,
    IMemoryCache cache,
    IOptions<OpenLibraryOptions> options,
    ILogger<OpenLibraryClient> logger) : IBookCatalog
{
    /// <summary>The only search fields we read; asking for fewer keeps responses small.</summary>
    public const string SearchFields = "key,title,subtitle,author_key,author_name,first_publish_year,cover_i,edition_count";

    private const int EditionsToRead = 5;

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<IReadOnlyList<CatalogWork>> SearchAsync(CatalogSearch search, CancellationToken cancellationToken)
    {
        var response = await GetCachedAsync<SearchResponse>(SearchPath(search), cancellationToken);
        return [.. (response?.Docs ?? []).Select(OpenLibraryMapper.ToCatalogWork).OfType<CatalogWork>()];
    }

    public async Task<CatalogWorkDetails?> GetWorkAsync(string workKey, CancellationToken cancellationToken)
    {
        var work = await GetCachedAsync<WorkRecord>($"/works/{Uri.EscapeDataString(workKey)}.json", cancellationToken);
        return work is null ? null : OpenLibraryMapper.ToDetails(workKey, work);
    }

    public async Task<IReadOnlyList<EditionContributor>> GetEditionContributorsAsync(string workKey, CancellationToken cancellationToken)
    {
        var path = $"/works/{Uri.EscapeDataString(workKey)}/editions.json?limit={EditionsToRead}";
        var editions = await GetCachedAsync<EditionsResponse>(path, cancellationToken);
        return editions is null ? [] : OpenLibraryMapper.ToContributors(editions);
    }

    internal string SearchPath(CatalogSearch search)
    {
        var query = new StringBuilder("/search.json?");
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                query.Append(name).Append('=').Append(Uri.EscapeDataString(value.Trim())).Append('&');
            }
        }

        Add("title", search.Title);
        Add("author", search.Author);
        Add("q", search.Query);
        Add("sort", search.Sort == CatalogSort.Editions ? "editions" : null);
        Add("fields", SearchFields);
        Add("limit", options.Value.SearchLimit.ToString(CultureInfo.InvariantCulture));
        return query.ToString().TrimEnd('&');
    }

    /// <summary>Responses (including "not found") are cached by path; failures are not.</summary>
    private async Task<T?> GetCachedAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        if (cache.TryGetValue(path, out T? cached))
        {
            return cached;
        }

        var value = await GetAsync<T>(path, cancellationToken);
        cache.Set(path, value, TimeSpan.FromMinutes(options.Value.CacheMinutes));
        return value;
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        try
        {
            using var response = await http.GetAsync(path, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new CatalogUnavailableException($"Open Library answered {(int)response.StatusCode}.");
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken)
                ?? throw new CatalogUnavailableException("Open Library returned an empty response.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // the caller gave up (e.g. the user started a new search): not an outage
        }
        catch (CatalogUnavailableException ex)
        {
            LogUnavailable(path, ex.Message);
            throw;
        }
        catch (Exception ex)
        {
            // Network errors, timeouts, an open circuit breaker, unreadable JSON.
            LogUnavailable(path, ex.GetType().Name);
            throw new CatalogUnavailableException("Open Library is unavailable.", ex);
        }
    }

    // Logs the path without its query string: the query string holds the user's search text.
    private void LogUnavailable(string path, string reason) => LogUnavailableCore(path.Split('?')[0], reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Open Library request {Path} failed: {Reason}")]
    private partial void LogUnavailableCore(string path, string reason);
}
