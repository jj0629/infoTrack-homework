using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FindThatBook.Core.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FindThatBook.Infrastructure.Gemini;

/// <summary>
/// Calls Gemini's generateContent with a system instruction, a JSON input and a required JSON output
/// schema, and returns the parsed answer. Any problem (no key, 429, timeout, block, truncated or
/// unparseable output) becomes <see cref="AiUnavailableException"/> so callers can fall back.
/// </summary>
public sealed partial class GeminiClient(HttpClient http, IOptions<GeminiOptions> options, ILogger<GeminiClient> logger)
{
    /// <summary>Our own JSON (prompt input and the answer schemas) is snake_case.</summary>
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>Gemini's own response envelope is camelCase (finishReason, usageMetadata…).</summary>
    private static readonly JsonSerializerOptions Envelope = new(JsonSerializerDefaults.Web);

    public bool IsConfigured => options.Value.IsConfigured;

    /// <param name="operation">A short name for logs, e.g. "extract".</param>
    /// <param name="systemInstruction">The rules. The user's text never goes here.</param>
    /// <param name="input">The data, serialized as JSON and sent as the user message.</param>
    /// <param name="schema">JSON Schema the answer must follow.</param>
    public async Task<T> GenerateAsync<T>(string operation, string systemInstruction, object input, JsonObject schema, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.IsConfigured)
        {
            throw new AiUnavailableException("No Gemini API key is configured.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1beta/models/{Uri.EscapeDataString(settings.Model)}:generateContent")
        {
            Content = new StringContent(BuildBody(settings, systemInstruction, input, schema).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("x-goog-api-key", settings.ApiKey); // a header, so the key never appears in a logged URL

        var clock = Stopwatch.StartNew();
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ErrorDetailAsync(response, cancellationToken);
                var message = response.StatusCode switch
                {
                    HttpStatusCode.TooManyRequests => $"Gemini rate limit reached (429). {detail}",
                    HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.NotFound
                        => $"Gemini rejected the request ({(int)response.StatusCode}): {detail}",
                    _ => $"Gemini answered {(int)response.StatusCode}. {detail}",
                };
                throw new AiUnavailableException(message.Trim());
            }

            var envelope = await response.Content.ReadFromJsonAsync<GenerateContentResponse>(Envelope, cancellationToken)
                ?? throw new AiUnavailableException("Gemini returned an empty response.");
            var answer = ReadAnswer(envelope);
            var usage = envelope.UsageMetadata;
            LogSuccess(operation, settings.Model, clock.ElapsedMilliseconds, usage?.PromptTokenCount, usage?.CandidatesTokenCount, usage?.ThoughtsTokenCount);

            return JsonSerializer.Deserialize<T>(answer, Json) ?? throw new AiUnavailableException("Gemini's answer was empty JSON.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (AiUnavailableException ex)
        {
            LogFailure(operation, settings.Model, clock.ElapsedMilliseconds, ex.Message);
            throw;
        }
        catch (Exception ex)
        {
            // Network errors, timeouts, an open circuit, JSON that doesn't fit the schema.
            LogFailure(operation, settings.Model, clock.ElapsedMilliseconds, ex.GetType().Name);
            throw new AiUnavailableException($"Gemini {operation} failed.", ex);
        }
    }

    internal static JsonObject BuildBody(GeminiOptions settings, string systemInstruction, object input, JsonObject schema)
    {
        var generation = new JsonObject
        {
            ["temperature"] = settings.Temperature,
            ["maxOutputTokens"] = settings.MaxOutputTokens,
            ["responseFormat"] = new JsonObject
            {
                // An enum name, not a MIME string: the API rejects "application/json" here.
                ["text"] = new JsonObject { ["mimeType"] = "APPLICATION_JSON", ["schema"] = schema.DeepClone() },
            },
        };
        if (!string.IsNullOrWhiteSpace(settings.ThinkingLevel))
        {
            generation["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = settings.ThinkingLevel };
        }

        return new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = systemInstruction }) },
            ["contents"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = JsonSerializer.Serialize(input, Json) }),
            }),
            ["generationConfig"] = generation,
        };
    }

    /// <summary>
    /// Google's own explanation of an error ({"error":{"message":…}}), shortened. Safe to log: it
    /// describes the request, and the key is only ever sent in a header.
    /// </summary>
    private static async Task<string> ErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        const int MaxLength = 400;
        try
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            var message = JsonNode.Parse(text)?["error"]?["message"]?.GetValue<string>() ?? text;
            return message.Length > MaxLength ? message[..MaxLength] + "…" : message;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or HttpRequestException)
        {
            return "(no details)";
        }
    }

    /// <summary>The answer text, or why there isn't a usable one.</summary>
    internal static string ReadAnswer(GenerateContentResponse envelope)
    {
        if (envelope.PromptFeedback?.BlockReason is { } blocked)
        {
            throw new AiUnavailableException($"Gemini blocked the prompt ({blocked}).");
        }

        var candidate = envelope.Candidates?.FirstOrDefault() ?? throw new AiUnavailableException("Gemini returned no answer.");
        if (candidate.FinishReason is not null and not "STOP")
        {
            throw new AiUnavailableException($"Gemini stopped early ({candidate.FinishReason}).");
        }

        // Thought summaries (if any) are flagged "thought"; the answer is everything else.
        var text = string.Concat((candidate.Content?.Parts ?? []).Where(p => p.Thought != true).Select(p => p.Text));
        return string.IsNullOrWhiteSpace(text) ? throw new AiUnavailableException("Gemini's answer was empty.") : text;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Gemini {Operation} succeeded in {ElapsedMs} ms (model {Model}; tokens: prompt {PromptTokens}, output {OutputTokens}, thinking {ThinkingTokens})")]
    private partial void LogSuccess(string operation, string model, long elapsedMs, int? promptTokens, int? outputTokens, int? thinkingTokens);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini {Operation} unavailable after {ElapsedMs} ms (model {Model}): {Reason}. Falling back.")]
    private partial void LogFailure(string operation, string model, long elapsedMs, string reason);
}

// The parts of generateContent's response we read.
internal sealed record GenerateContentResponse(IReadOnlyList<GeminiCandidate>? Candidates, GeminiPromptFeedback? PromptFeedback, GeminiUsage? UsageMetadata);

internal sealed record GeminiCandidate(GeminiContent? Content, string? FinishReason);

internal sealed record GeminiContent(IReadOnlyList<GeminiPart>? Parts);

internal sealed record GeminiPart(string? Text, bool? Thought);

internal sealed record GeminiPromptFeedback(string? BlockReason);

internal sealed record GeminiUsage(int? PromptTokenCount, int? CandidatesTokenCount, int? ThoughtsTokenCount, int? TotalTokenCount);
