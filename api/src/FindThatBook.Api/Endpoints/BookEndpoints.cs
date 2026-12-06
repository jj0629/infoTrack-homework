using FindThatBook.Api.Contracts;
using FindThatBook.Api.Setup;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Parsing;
using FindThatBook.Core.Ports;
using FindThatBook.Core.Search;
using FindThatBook.Infrastructure.Gemini;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace FindThatBook.Api.Endpoints;

public static class BookEndpoints
{
    public static void MapBookEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/books/search", SearchAsync)
            .RequireRateLimiting(ServiceSetup.SearchRateLimitPolicy)
            .WithName("SearchBooks")
            .WithSummary("Find the book a messy query most likely refers to.")
            .WithDescription("Returns up to 5 ranked candidates, each with a one-sentence explanation. Set rerank=true to let AI reorder results within a tier.")
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .ProducesProblem(StatusCodes.Status504GatewayTimeout);

        api.MapGet("/ranking-rules", GetRankingRules)
            .WithName("GetRankingRules")
            .WithSummary("The match tiers, strongest first, and how results are ordered within a tier.");

        api.MapGet("/about", GetAbout)
            .WithName("GetAbout")
            .WithSummary("Version, AI model and the limits the app runs with.");

        api.MapGet("/status", GetStatusAsync)
            .WithName("GetStatus")
            .WithSummary("Whether the API, Gemini and Open Library are reachable (cached for 60 seconds).");
    }

    /// <param name="q">The query: a title, author, keywords or a mix. Up to 200 characters.</param>
    /// <param name="rerank">Let AI reorder results within the same tier. Default false.</param>
    private static async Task<Results<Ok<SearchResponse>, ValidationProblem, ProblemHttpResult>> SearchAsync(
        string? q, bool? rerank, BookSearchService search, CancellationToken cancellationToken)
    {
        var query = QuerySanitizer.Clean(q);
        if (query.Length == 0)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["q"] = ["Enter a title, an author or some keywords."] });
        }

        if (QuerySanitizer.IsTooLong(query))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["q"] = [$"Queries can be at most {QuerySanitizer.MaxLength} characters."] });
        }

        try
        {
            var outcome = await search.SearchAsync(query, rerank ?? false, cancellationToken);
            return TypedResults.Ok(SearchMapping.ToResponse(outcome));
        }
        catch (CatalogUnavailableException)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Book search is temporarily unavailable",
                detail: "Open Library isn't responding right now. Please try again in a moment.");
        }
        catch (SearchTimedOutException)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status504GatewayTimeout,
                title: "The search took too long",
                detail: "Please try again. Repeating a search is usually much faster.");
        }
    }

    private static Ok<RankingRulesResponse> GetRankingRules() => TypedResults.Ok(new RankingRulesResponse(
        [.. TierDefinitions.All.Select(t => new TierDto((int)t.Tier, t.Tier, t.Label, t.Description, t.ExampleQuery, t.ExampleOutcome))],
        TierDefinitions.WithinTierOrder));

    private static Ok<AboutResponse> GetAbout(
        IOptions<GeminiOptions> gemini, IOptions<RateLimitingOptions> rateLimiting, SearchSettings search) =>
        TypedResults.Ok(new AboutResponse(
            "Find That Book",
            ServiceSetup.AppVersion,
            "Justin Neft",
            "https://github.com/jj0629/infoTrack-homework",
            new AiInfo("Gemini", gemini.Value.Model, gemini.Value.IsConfigured),
            new LimitsInfo(
                QuerySanitizer.MaxLength,
                search.MaxResults,
                search.TotalBudget.TotalSeconds,
                new RateLimitInfo(rateLimiting.Value.Enabled, rateLimiting.Value.PermitLimit, rateLimiting.Value.WindowSeconds))));

    private static async Task<Ok<StatusResponse>> GetStatusAsync(StatusService status) =>
        TypedResults.Ok(await status.GetAsync());
}
