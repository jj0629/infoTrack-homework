using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;

namespace FindThatBook.Api.Contracts;

/// <summary>GET /api/ranking-rules: the tiers as Core defines them.</summary>
public sealed record RankingRulesResponse(IReadOnlyList<TierDto> Tiers, IReadOnlyList<string> WithinTierOrder);

public sealed record TierDto(int Tier, MatchTier Key, string Label, string Description, string ExampleQuery, string ExampleOutcome);

/// <summary>GET /api/about: what the app is running with, so the About and Usage panels never drift from config.</summary>
public sealed record AboutResponse(string Name, string Version, string Author, string RepositoryUrl, AiInfo Ai, LimitsInfo Limits);

public sealed record AiInfo(string Provider, string Model, bool Configured);

public sealed record LimitsInfo(int MaxQueryLength, int MaxResults, double SearchBudgetSeconds, RateLimitInfo RateLimit);

public sealed record RateLimitInfo(bool Enabled, int PermitLimit, int WindowSeconds);

/// <summary>GET /api/status: whether each part is reachable. "api" is always live if this answers.</summary>
public sealed record StatusResponse(DependencyState Api, DependencyState Gemini, DependencyState OpenLibrary, DateTimeOffset CheckedAt);
