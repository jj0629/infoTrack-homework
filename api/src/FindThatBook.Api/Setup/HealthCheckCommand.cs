namespace FindThatBook.Api.Setup;

/// <summary>
/// Lets Docker check the container's health without curl in the image:
/// <c>dotnet FindThatBook.Api.dll --healthcheck</c> calls this app's own /health and exits 0 (healthy)
/// or 1 (unhealthy), instead of starting the web server.
/// </summary>
public static class HealthCheckCommand
{
    public const string Flag = "--healthcheck";

    public static async Task<int> RunAsync(HttpClient http, Uri healthUrl, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(healthUrl, cancellationToken);
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return 1;
        }
    }

    /// <summary>The first port the app listens on inside the container (ASP.NET's default there is 8080).</summary>
    public static Uri LocalHealthUrl() =>
        new($"http://localhost:{(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080").Split(';')[0]}/health");
}
