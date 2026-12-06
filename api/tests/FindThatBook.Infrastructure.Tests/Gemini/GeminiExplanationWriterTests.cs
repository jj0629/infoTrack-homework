using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.Gemini;
using FindThatBook.Infrastructure.Tests.Support;
using static FindThatBook.Infrastructure.Tests.Support.GeminiHost;

namespace FindThatBook.Infrastructure.Tests.Gemini;

public sealed class GeminiExplanationWriterTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static ExplanationRequest Candidate(string id, string title = "The Hobbit") => new(id, "hobbit dixon", title, new MatchFacts(
        MatchTier.ExactTitleContributor, HypothesisKind.Literal, TitleMatch.Exact, AuthorMatch.Contributor, "hobbit", "dixon",
        "Charles Dixon", "adaptor", ["J.R.R. Tolkien"], [new Contributor("Charles Dixon", "adaptor")], 1990, null, false,
        WorkVariant.None, 10, 1, []));

    [Fact]
    public async Task Sends_only_facts_and_keeps_valid_explanations()
    {
        var network = new FakeHttpHandler(_ => Answer(new
        {
            explanations = new[]
            {
                new { id = "c1", text = "Exact title; Dixon is listed as adaptor, and Tolkien is the primary author." },
                new { id = "c1", text = "A duplicate for the same id is ignored." },
                new { id = "c2", text = "**Great pick!** You will love it." },               // markdown: rejected
                new { id = "c3", text = string.Join(' ', Enumerable.Repeat("word", 60)) },    // too long: rejected
                new { id = "c9", text = "An id we never sent." },                             // unknown: ignored
            },
        }));

        var result = await Create(network).Writer().ExplainAsync([Candidate("c1"), Candidate("c2"), Candidate("c3")], rerank: false, _ct);

        Assert.Equal(["c1"], result.Explanations.Keys);
        Assert.StartsWith("Exact title; Dixon", result.Explanations["c1"]);
        Assert.Null(result.PreferredOrder);

        var body = Body(network);
        var candidate = body["contents"]![0]!["parts"]![0]!["text"]!.ToString();
        Assert.Contains("\"matched_person_role\":\"adaptor\"", candidate);
        Assert.Contains("\"author_match\":\"contributor\"", candidate);
        Assert.Null(body["generationConfig"]!["responseFormat"]!["text"]!["schema"]!["properties"]!["preferred_order"]);
    }

    [Fact]
    public async Task Rerank_asks_for_an_order_and_keeps_only_known_ids()
    {
        var network = new FakeHttpHandler(_ => Answer(new
        {
            explanations = new[] { new { id = "c1", text = "One." }, new { id = "c2", text = "Two." } },
            preferred_order = new[] { "c2", "c9", "c1", "c2" },
        }));

        var result = await Create(network).Writer().ExplainAsync([Candidate("c1"), Candidate("c2")], rerank: true, _ct);

        Assert.Equal(["c2", "c1"], result.PreferredOrder);
        var body = Body(network);
        Assert.NotNull(body["generationConfig"]!["responseFormat"]!["text"]!["schema"]!["properties"]!["preferred_order"]);
        Assert.Contains("preferred_order", body["systemInstruction"]!["parts"]![0]!["text"]!.ToString());
    }

    [Fact]
    public async Task Nothing_to_explain_makes_no_call()
    {
        var network = new FakeHttpHandler(_ => throw new InvalidOperationException("should not be called"));

        var result = await Create(network).Writer().ExplainAsync([], rerank: true, _ct);

        Assert.Empty(result.Explanations);
        Assert.Empty(network.Requests);
    }

    [Theory]
    [InlineData("Exact title match; Tolkien is the primary author.", true)]
    [InlineData("", false)]
    [InlineData("Line one.\nLine two.", false)]
    [InlineData("See https://example.com for more.", false)]
    [InlineData("- a bullet", false)]
    public void Acceptable_explanations(string text, bool expected) =>
        Assert.Equal(expected, GeminiExplanationWriter.IsAcceptable(text));
}
