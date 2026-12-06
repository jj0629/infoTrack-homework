using System.Text.Json;
using System.Text.Json.Nodes;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Infrastructure.Tests.Support;

/// <summary>Builds the Gemini services exactly as the app registers them, with a fake network.</summary>
public static class GeminiHost
{
    public const string TestKey = "test-key-123";

    public static ServiceProvider Create(FakeHttpHandler network, string? apiKey = TestKey)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Gemini:ApiKey"] = apiKey,
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddGemini(configuration).ConfigurePrimaryHttpMessageHandler(() => network);
        return services.BuildServiceProvider();
    }

    public static IQueryExtractor Extractor(this ServiceProvider services) => services.GetRequiredService<IQueryExtractor>();

    public static IExplanationWriter Writer(this ServiceProvider services) => services.GetRequiredService<IExplanationWriter>();

    /// <summary>A generateContent response whose answer text is <paramref name="answer"/> (serialized to JSON).</summary>
    public static HttpResponseMessage Answer(object answer, string finishReason = "STOP") =>
        AnswerText(JsonSerializer.Serialize(answer), finishReason);

    public static HttpResponseMessage AnswerText(string text, string finishReason = "STOP") =>
        FakeHttpHandler.Json(new JsonObject
        {
            ["candidates"] = new JsonArray(new JsonObject
            {
                ["content"] = new JsonObject { ["role"] = "model", ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) },
                ["finishReason"] = finishReason,
            }),
            ["usageMetadata"] = new JsonObject { ["promptTokenCount"] = 500, ["candidatesTokenCount"] = 120, ["thoughtsTokenCount"] = 0, ["totalTokenCount"] = 620 },
        }.ToJsonString());

    /// <summary>The JSON body of the only request the fake network received.</summary>
    public static JsonNode Body(FakeHttpHandler network) => JsonNode.Parse(Assert.Single(network.Bodies)!)!;
}
