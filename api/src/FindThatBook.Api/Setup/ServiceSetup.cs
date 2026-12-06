using System.Diagnostics;
using System.Threading.RateLimiting;
using FindThatBook.Core.Search;
using FindThatBook.Infrastructure;
using Microsoft.AspNetCore.HttpOverrides;

namespace FindThatBook.Api.Setup;

/// <summary>Registers the app's services. Keeps Program.cs a short, readable outline.</summary>
public static class ServiceSetup
{
    public const string SearchRateLimitPolicy = "search";

    public static IServiceCollection AddFindThatBook(this IServiceCollection services, IConfiguration configuration)
    {
        // Outside services (Infrastructure) and the search pipeline (Core).
        services.AddOpenLibraryCatalog(configuration);
        services.AddGemini(configuration);
        services.AddSingleton(configuration.GetSection("Search").Get<SearchSettings>() ?? new SearchSettings());
        services.AddSingleton(TimeProvider.System);
        services.AddTransient<BookSearchService>();
        services.AddSingleton<StatusService>();

        services.AddRateLimiting(configuration);
        services.AddReverseProxySupport(configuration);
        return services;
    }

    /// <summary>A fixed window per client IP on the search endpoint. 429s are ProblemDetails like every other error.</summary>
    private static void AddRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(RateLimitingOptions.SectionName);
        var settings = section.Get<RateLimitingOptions>() ?? new RateLimitingOptions();
        services.Configure<RateLimitingOptions>(section);

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(SearchRateLimitPolicy, http => settings.Enabled
                ? RateLimitPartition.GetFixedWindowLimiter(
                    http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = settings.PermitLimit,
                        Window = TimeSpan.FromSeconds(settings.WindowSeconds),
                        QueueLimit = 0,
                    })
                : RateLimitPartition.GetNoLimiter("unlimited"));

            limiter.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Too many searches",
                        Detail = "Please wait a moment before searching again.",
                    },
                });
            };
        });
    }

    private static void AddReverseProxySupport(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(ReverseProxyOptions.SectionName).Get<ReverseProxyOptions>() ?? new ReverseProxyOptions();
        services.Configure<ReverseProxyOptions>(configuration.GetSection(ReverseProxyOptions.SectionName));
        if (!settings.TrustForwardedHeaders)
        {
            return;
        }

        services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // nginx's container address isn't known in advance; the API isn't exposed except through it.
            forwarded.KnownIPNetworks.Clear();
            forwarded.KnownProxies.Clear();
        });
    }

    /// <summary>"1.0.0" (without the "+commit" suffix the build appends).</summary>
    public static string AppVersion { get; } =
        (FileVersionInfo.GetVersionInfo(typeof(ServiceSetup).Assembly.Location).ProductVersion ?? "1.0.0").Split('+')[0];
}
