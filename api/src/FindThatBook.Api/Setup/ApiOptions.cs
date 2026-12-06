namespace FindThatBook.Api.Setup;

/// <summary>Per-client limit on searches, bound from "RateLimiting". Set high for the demo via config or environment.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public bool Enabled { get; set; } = true;

    public int PermitLimit { get; set; } = 60;

    public int WindowSeconds { get; set; } = 60;
}

/// <summary>
/// Bound from "ReverseProxy". In Docker the API only receives traffic through nginx, so it trusts
/// nginx's X-Forwarded-For header to learn each client's real IP (for per-client rate limiting).
/// Leave false whenever the API is reachable directly, or clients could fake their IP.
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    public bool TrustForwardedHeaders { get; set; }
}
