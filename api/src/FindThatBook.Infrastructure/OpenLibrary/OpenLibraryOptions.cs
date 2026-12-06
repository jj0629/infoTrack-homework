namespace FindThatBook.Infrastructure.OpenLibrary;

/// <summary>Settings for the Open Library client, bound from the "OpenLibrary" configuration section.</summary>
public sealed class OpenLibraryOptions
{
    public const string SectionName = "OpenLibrary";

    public string BaseUrl { get; set; } = "https://openlibrary.org";

    /// <summary>
    /// Sent in the User-Agent header. Open Library asks clients to identify themselves with a contact,
    /// and gives identified clients a higher rate limit (3 req/s instead of 1).
    /// </summary>
    public string? ContactEmail { get; set; }

    /// <summary>Our own ceiling on outgoing requests, shared by every request the app makes.</summary>
    public double RequestsPerSecond { get; set; } = 3;

    /// <summary>Results requested per search.</summary>
    public int SearchLimit { get; set; } = 20;

    /// <summary>How long responses are cached. Book data changes rarely.</summary>
    public int CacheMinutes { get; set; } = 60;

    /// <summary>
    /// Timeout for one attempt. Open Library answers repeat queries in under a second but can take
    /// 7+ seconds for a query it hasn't seen recently. Kept under the 10-second search budget.
    /// </summary>
    public int AttemptTimeoutSeconds { get; set; } = 7;

    /// <summary>Timeout across all attempts (including the retry). The search budget usually ends things sooner.</summary>
    public int TotalTimeoutSeconds { get; set; } = 15;
}
