using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.Gemini;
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

        // Status probe: its own client, short timeout, no retry (a status check should answer quickly).
        services.AddHttpClient<OpenLibraryProbe>(http =>
        {
            http.BaseAddress = new Uri(settings.BaseUrl);
            http.Timeout = ProbeTimeout;
            http.DefaultRequestHeaders.UserAgent.TryParseAdd(UserAgent(settings.ContactEmail));
        }).AddHttpMessageHandler<OpenLibraryThrottlingHandler>();
        services.AddTransient<IDependencyProbe>(sp => sp.GetRequiredService<OpenLibraryProbe>());

        return builder;
    }

    /// <summary>How long a status probe may take before the dependency counts as unreachable.</summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gemini as the <see cref="IQueryExtractor"/> and <see cref="IExplanationWriter"/>. Registered even
    /// without an API key: calls then fail fast with AiUnavailableException and Core falls back.
    /// </summary>
    public static IHttpClientBuilder AddGemini(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(GeminiOptions.SectionName);
        var settings = section.Get<GeminiOptions>() ?? new GeminiOptions();

        services.Configure<GeminiOptions>(section);
        services.AddTransient<IQueryExtractor, GeminiQueryExtractor>();
        services.AddTransient<IExplanationWriter, GeminiExplanationWriter>();

        services.AddHttpClient<GeminiProbe>(http =>
        {
            http.BaseAddress = new Uri(settings.BaseUrl);
            http.Timeout = ProbeTimeout;
        });
        services.AddTransient<IDependencyProbe>(sp => sp.GetRequiredService<GeminiProbe>());

        var builder = services.AddHttpClient<GeminiClient>(http => http.BaseAddress = new Uri(settings.BaseUrl));
        builder.AddStandardResilienceHandler(resilience =>
        {
            resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(settings.AttemptTimeoutSeconds);
            resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(settings.TotalTimeoutSeconds);
            resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(Math.Max(30, 2 * settings.AttemptTimeoutSeconds));
            resilience.Retry.MaxRetryAttempts = 1;
            resilience.Retry.Delay = TimeSpan.FromMilliseconds(300);
            // Retry network errors, timeouts and 5xx, but never 429: retrying a rate limit only burns
            // quota and time, and the non-AI fallback is instant.
            resilience.Retry.ShouldHandle = args => ValueTask.FromResult(args.Outcome switch
            {
                { Exception: HttpRequestException or TimeoutException or Polly.Timeout.TimeoutRejectedException } => true,
                { Result: { } response } => (int)response.StatusCode >= 500,
                _ => false,
            });
        });

        return builder;
    }

    /// <summary>"FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework; you@example.com)"</summary>
    internal static string UserAgent(string? contactEmail) =>
        string.IsNullOrWhiteSpace(contactEmail)
            ? "FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework)"
            : $"FindThatBook/1.0 (+https://github.com/jj0629/infoTrack-homework; {contactEmail.Trim()})";
}
