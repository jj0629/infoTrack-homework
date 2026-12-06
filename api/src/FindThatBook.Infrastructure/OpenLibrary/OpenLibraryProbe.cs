using FindThatBook.Core.Ports;

namespace FindThatBook.Infrastructure.OpenLibrary;

/// <summary>Is Open Library answering? One tiny, uncached search through the shared rate limiter.</summary>
public sealed class OpenLibraryProbe(HttpClient http) : IDependencyProbe
{
    // A popular word: answers fast and is cached on Open Library's side. ("q=the" is rejected with a 422.)
    public const string ProbePath = "/search.json?q=hobbit&limit=1&fields=key";

    public string Name => "open_library";

    public async Task<DependencyState> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(ProbePath, cancellationToken);
            return response.IsSuccessStatusCode ? DependencyState.Live : DependencyState.NoConnection;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return DependencyState.NoConnection;
        }
    }
}
