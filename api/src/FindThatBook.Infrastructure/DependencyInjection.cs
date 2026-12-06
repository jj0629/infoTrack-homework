using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.OpenLibrary;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Infrastructure;

/// <summary>Registers Infrastructure's implementations of Core's ports.</summary>
public static class DependencyInjection
{
    /// <summary>
    /// Open Library as the <see cref="IBookCatalog"/>. Handlers run outermost first: resilience
    /// (total timeout → retry → circuit breaker → attempt timeout), then the shared rate limiter,
    /// so every attempt, retries included, waits its turn.
    /// </summary>
    public static IHttpClientBuilder AddOpenLibraryCatalog(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(OpenLibraryOptions.SectionName);
        var settings = section.Get<OpenLibraryOptions>() ?? new OpenLibraryOptions();

        services.Configure<OpenLibraryOptions>(section);
        services.AddMemoryCache();
        services.AddSingleton<OpenLibraryRateLimiter>();
        services.AddTransient<OpenLibraryThrottlingHandler>();

        var builder = services.AddHttpClient<IBookCatalog, OpenLibraryClient>(http =>
        {
            http.BaseAddress = new Uri(settings.BaseUrl);
            http.DefaultRequestHeaders.UserAgent.TryParseAdd(UserAgent(settings.ContactEmail));
        });

        builder.AddStandardResilienceHandler(resilience =>
        {
            resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(settings.AttemptTimeoutSeconds);
            resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(settings.TotalTimeoutSeconds);
            resilience.Retry.MaxRetryAttempts = 1;
            resilience.Retry.Delay = TimeSpan.FromMilliseconds(500);
            // The breaker must observe at least two attempt timeouts' worth of traffic.
            resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(Math.Max(30, 2 * settings.AttemptTimeoutSeconds));
        });
        builder.AddHttpMessageHandler<OpenLibraryThrottlingHandler>();

        return builder;
    }

    /// <summary>"FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework; you@example.com)"</summary>
    internal static string UserAgent(string? contactEmail) =>
        string.IsNullOrWhiteSpace(contactEmail)
            ? "FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework)"
            : $"FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework; {contactEmail.Trim()})";
}
