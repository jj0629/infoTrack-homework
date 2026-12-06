using FindThatBook.Api.Contracts;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Caching.Memory;

namespace FindThatBook.Api.Setup;

/// <summary>
/// Runs every dependency probe in parallel and caches the answer for a minute, so the UI can poll
/// without hammering Open Library or Gemini.
/// </summary>
public sealed class StatusService(IEnumerable<IDependencyProbe> probes, IMemoryCache cache, TimeProvider time)
{
    public static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);
    private const string CacheKey = "dependency-status";

    public async Task<StatusResponse> GetAsync()
    {
        if (cache.TryGetValue(CacheKey, out StatusResponse? cached) && cached is not null)
        {
            return cached;
        }

        // Not tied to the caller's request: a status result is shared by everyone for a minute.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var results = await Task.WhenAll(probes.Select(async p => (p.Name, State: await p.CheckAsync(timeout.Token))));
        DependencyState StateOf(string name) =>
            results.FirstOrDefault(r => r.Name == name) is { Name: not null } r ? r.State : DependencyState.NotConfigured;

        var status = new StatusResponse(DependencyState.Live, StateOf("gemini"), StateOf("open_library"), time.GetUtcNow());
        cache.Set(CacheKey, status, CacheFor);
        return status;
    }
}
