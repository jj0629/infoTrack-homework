using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Infrastructure.Tests.Gemini;

/// <summary>
/// Real calls to Gemini, skipped unless GEMINI_API_KEY is set, so normal test runs (and CI) never
/// need a key or spend quota. To run them on your machine:
/// <code>GEMINI_API_KEY=your-key dotnet test --project tests/FindThatBook.Infrastructure.Tests</code>
/// Optionally set GEMINI_MODEL to try another model, or GEMINI_THINKING_LEVEL ("" for the model default).
/// </summary>
public sealed class LiveGeminiTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static ServiceProvider Services()
    {
        var key = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(key), "Set GEMINI_API_KEY to run live Gemini tests.");

        var settings = new Dictionary<string, string?> { ["Gemini:ApiKey"] = key };
        if (Environment.GetEnvironmentVariable("GEMINI_MODEL") is { Length: > 0 } model)
        {
            settings["Gemini:Model"] = model;
        }

        if (Environment.GetEnvironmentVariable("GEMINI_THINKING_LEVEL") is { } thinking)
        {
            settings["Gemini:ThinkingLevel"] = thinking; // empty = leave thinking at the model's default
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGemini(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Live_extract_understands_the_briefs_examples()
    {
        var extractor = Services().GetRequiredService<IQueryExtractor>();

        var result = await extractor.ExtractAsync(["tolkien hobbit illustrated deluxe 1937", "austen bennet"], _ct);

        var hobbit = result[0].First(h => h.Kind == HypothesisKind.Literal);
        Assert.Contains("hobbit", hobbit.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("tolkien", hobbit.Author, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(result[1], h => h.Kind == HypothesisKind.Inferred && h.Title!.Contains("Pride", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Live_explain_returns_a_grounded_sentence()
    {
        var writer = Services().GetRequiredService<IExplanationWriter>();
        var facts = new MatchFacts(MatchTier.ExactTitleContributor, HypothesisKind.Literal, TitleMatch.Exact, AuthorMatch.Contributor,
            "hobbit", "dixon", "Charles Dixon", "adaptor", ["J.R.R. Tolkien"], [new Contributor("Charles Dixon", "adaptor")],
            1990, null, false, WorkVariant.None, 10, 0, []);

        var result = await writer.ExplainAsync([new ExplanationRequest("c1", "hobbit dixon", "The Hobbit", facts)], rerank: false, _ct);

        var sentence = result.Explanations["c1"];
        Assert.Contains("Tolkien", sentence, StringComparison.Ordinal);
        Assert.Contains("Dixon", sentence, StringComparison.Ordinal);
        TestContext.Current.SendDiagnosticMessage($"Gemini explained: {sentence}");
    }
}
