using FindThatBook.Core.Ports;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.Gemini;

/// <summary>
/// Is Gemini usable? Looks up the configured model ("models.get"), which checks the key and the model
/// name without generating anything, so it doesn't use generation quota.
/// </summary>
public sealed class GeminiProbe(HttpClient http, IOptions<GeminiOptions> options) : IDependencyProbe
{
    public string Name => "gemini";

    public async Task<DependencyState> CheckAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            return DependencyState.NotConfigured;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/v1beta/models/{Uri.EscapeDataString(settings.Model)}");
            request.Headers.Add("x-goog-api-key", settings.ApiKey);
            using var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode ? DependencyState.Live : DependencyState.NoConnection;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return DependencyState.NoConnection;
        }
    }
}
