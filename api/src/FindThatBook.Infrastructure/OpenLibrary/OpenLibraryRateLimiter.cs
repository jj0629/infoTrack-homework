using System.Threading.RateLimiting;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.OpenLibrary;

/// <summary>
/// One limiter for the whole app (a singleton), so all concurrent searches together stay under
/// Open Library's limit. Requests are spaced evenly; extra requests wait in a queue.
/// </summary>
public sealed class OpenLibraryRateLimiter : IDisposable
{
    private const int MaxQueuedRequests = 100;

    public OpenLibraryRateLimiter(IOptions<OpenLibraryOptions> options)
    {
        var perSecond = Math.Max(0.1, options.Value.RequestsPerSecond);
        Limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
        {
            TokenLimit = 1, // no bursts: a burst of 3 plus a refill would briefly exceed 3 per second
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1 / perSecond),
            QueueLimit = MaxQueuedRequests,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
    }

    public RateLimiter Limiter { get; }

    public void Dispose() => Limiter.Dispose();
}

/// <summary>Waits for the shared limiter before each outgoing request (including retries).</summary>
internal sealed class OpenLibraryThrottlingHandler(OpenLibraryRateLimiter rateLimiter) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var lease = await rateLimiter.Limiter.AcquireAsync(1, cancellationToken);
        if (!lease.IsAcquired)
        {
            throw new CatalogUnavailableException("Too many requests are waiting for Open Library.");
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
