using System.Net;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;
using FindThatBook.Infrastructure.Tests.Support;
using static FindThatBook.Infrastructure.Tests.Support.GeminiHost;

namespace FindThatBook.Infrastructure.Tests.Gemini;

public sealed class GeminiQueryExtractorTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static object Hypothesis(string kind, string? title, string? author, int? year = null, string[]? edition = null, string[]? free = null) =>
        new { kind, title, author, year, edition_keywords = edition ?? [], free_terms = free ?? [] };

    [Fact]
    public async Task Sends_the_query_as_data_with_a_schema_and_the_key_in_a_header()
    {
        var network = new FakeHttpHandler(_ => Answer(new { queries = new[] { new { id = "q1", hypotheses = Array.Empty<object>() } } }));

        await Create(network).Extractor().ExtractAsync(["tolkien hobbit"], _ct);

        var request = Assert.Single(network.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v1beta/models/gemini-3.5-flash-lite:generateContent", request.RequestUri!.AbsolutePath);
        Assert.Equal(TestKey, Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain(TestKey, request.RequestUri.ToString());

        var body = Body(network);
        var config = body["generationConfig"]!;
        Assert.Equal("APPLICATION_JSON", (string?)config["responseFormat"]!["text"]!["mimeType"]);
        Assert.NotNull(config["responseFormat"]!["text"]!["schema"]!["properties"]!["queries"]);
        Assert.Equal("MINIMAL", (string?)config["thinkingConfig"]!["thinkingLevel"]);

        // The user's words travel as JSON data in the user message, never inside the instructions.
        var userText = (string)body["contents"]![0]!["parts"]![0]!["text"]!;
        Assert.Equal("""{"queries":[{"id":"q1","text":"tolkien hobbit"}]}""", userText);
        Assert.DoesNotContain("tolkien", (string)body["systemInstruction"]!["parts"]![0]!["text"]!);
    }

    [Fact]
    public async Task Maps_hypotheses_per_query_and_enforces_no_expansion()
    {
        var network = new FakeHttpHandler(_ => Answer(new
        {
            queries = new object[]
            {
                new { id = "q2", hypotheses = new[] { Hypothesis("literal", null, "austen", free: ["bennet"]), Hypothesis("inferred", "Pride and Prejudice", "Jane Austen") } },
                new { id = "q1", hypotheses = new[]
                {
                    Hypothesis("literal", "The Hobbit: Deluxe Illustrated Edition", "J.R.R. Tolkien"), // adds words: dropped
                    Hypothesis("literal", "hobbit", "tolkien", 1937, ["illustrated", "deluxe"]),
                } },
            },
        }));

        var result = await Create(network).Extractor().ExtractAsync(["tolkien hobbit illustrated deluxe 1937", "austen bennet"], _ct);

        var hobbit = Assert.Single(result[0]);
        Assert.Equal(new QueryHypothesis("hobbit", "tolkien", 1937, hobbit.EditionKeywords, hobbit.FreeTerms, HypothesisKind.Literal), hobbit);
        Assert.Equal(["illustrated", "deluxe"], hobbit.EditionKeywords);

        Assert.Equal([HypothesisKind.Literal, HypothesisKind.Inferred], result[1].Select(h => h.Kind));
        Assert.Equal("Pride and Prejudice", result[1][1].Title);
    }

    [Fact]
    public async Task An_answer_missing_a_query_is_unusable() =>
        await Assert.ThrowsAsync<AiUnavailableException>(() =>
            Create(new FakeHttpHandler(_ => Answer(new { queries = new[] { new { id = "q1", hypotheses = Array.Empty<object>() } } })))
                .Extractor().ExtractAsync(["one", "two"], _ct));

    [Fact]
    public async Task Without_an_api_key_it_fails_fast_without_calling_gemini()
    {
        var network = new FakeHttpHandler(_ => throw new InvalidOperationException("should not be called"));

        await Assert.ThrowsAsync<AiUnavailableException>(() => Create(network, apiKey: null).Extractor().ExtractAsync(["x"], _ct));
        Assert.Empty(network.Requests);
    }

    [Fact]
    public async Task A_rate_limit_is_not_retried()
    {
        var network = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests));

        var error = await Assert.ThrowsAsync<AiUnavailableException>(() => Create(network).Extractor().ExtractAsync(["x"], _ct));

        Assert.Contains("429", error.Message);
        Assert.Single(network.Requests);
    }

    [Fact]
    public async Task A_rejected_request_reports_googles_reason()
    {
        var network = new FakeHttpHandler(_ => FakeHttpHandler.Json(
            """{"error":{"code":400,"message":"Invalid JSON payload received. Unknown name \"foo\"","status":"INVALID_ARGUMENT"}}""",
            HttpStatusCode.BadRequest));

        var error = await Assert.ThrowsAsync<AiUnavailableException>(() => Create(network).Extractor().ExtractAsync(["x"], _ct));

        Assert.Equal("Gemini rejected the request (400): Invalid JSON payload received. Unknown name \"foo\"", error.Message);
    }

    [Fact]
    public async Task A_server_error_is_retried_once()
    {
        var network = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsAsync<AiUnavailableException>(() => Create(network).Extractor().ExtractAsync(["x"], _ct));
        Assert.Equal(2, network.Requests.Count);
    }

    public static TheoryData<string, HttpResponseMessage> UnusableAnswers() => new()
    {
        { "blocked prompt", FakeHttpHandler.Json("""{"promptFeedback":{"blockReason":"SAFETY"}}""") },
        { "no candidates", FakeHttpHandler.Json("""{"candidates":[]}""") },
        { "cut off", AnswerText("""{"queries":[{"id":"q1","hypo""", "MAX_TOKENS") },
        { "not json", AnswerText("Sure! Here are some books you might like.") },
        { "wrong shape", AnswerText("""{"queries":"oops"}""") },
        { "bad key", new HttpResponseMessage(HttpStatusCode.BadRequest) },
    };

    [Theory]
    [MemberData(nameof(UnusableAnswers))]
    public async Task Unusable_answers_become_ai_unavailable(string because, HttpResponseMessage response)
    {
        var error = await Assert.ThrowsAsync<AiUnavailableException>(() =>
            Create(new FakeHttpHandler(_ => response)).Extractor().ExtractAsync(["x"], _ct));
        Assert.NotNull(error.Message);
        Assert.NotEmpty(because);
    }

    [Fact]
    public async Task Thought_parts_are_ignored()
    {
        var network = new FakeHttpHandler(_ => FakeHttpHandler.Json("""
            {"candidates":[{"finishReason":"STOP","content":{"parts":[
              {"text":"Let me think about this...","thought":true},
              {"text":"{\"queries\":[{\"id\":\"q1\",\"hypotheses\":[]}]}"}
            ]}}]}
            """));

        var result = await Create(network).Extractor().ExtractAsync(["x"], _ct);

        Assert.Empty(Assert.Single(result));
    }
}
