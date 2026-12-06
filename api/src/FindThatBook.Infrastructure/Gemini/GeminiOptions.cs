namespace FindThatBook.Infrastructure.Gemini;

/// <summary>Settings for Gemini, bound from the "Gemini" configuration section.</summary>
public sealed class GeminiOptions
{
    public const string SectionName = "Gemini";

    /// <summary>
    /// From user-secrets (development) or the GEMINI_API_KEY environment variable (Docker). Never in a
    /// committed file. Without it the app runs with its non-AI fallbacks.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>Google recommends 3.5 Flash-Lite for new projects; its thinking defaults to minimal.</summary>
    public string Model { get; set; } = "gemini-3.5-flash-lite";

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";

    /// <summary>MINIMAL, LOW, MEDIUM or HIGH (Gemini 3+). Empty to use the model's default.</summary>
    public string? ThinkingLevel { get; set; } = "MINIMAL";

    /// <summary>0 for repeatable answers. Ignored by Gemini 3.6 Flash and newer.</summary>
    public double Temperature { get; set; }

    public int MaxOutputTokens { get; set; } = 2048;

    public int AttemptTimeoutSeconds { get; set; } = 10;

    public int TotalTimeoutSeconds { get; set; } = 15;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
