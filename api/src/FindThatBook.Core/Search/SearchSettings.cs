namespace FindThatBook.Core.Search;

/// <summary>Time budget and limits for one search. Bound from the "Search" configuration section by the API.</summary>
public sealed record SearchSettings
{
    /// <summary>The whole search must finish within this.</summary>
    public TimeSpan TotalBudget { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Longest wait for Gemini to understand the query before using the fallback parser.</summary>
    public TimeSpan ExtractBudget { get; init; } = TimeSpan.FromSeconds(2.5);

    /// <summary>Longest wait for Gemini's explanations before using templates.</summary>
    public TimeSpan ExplainBudget { get; init; } = TimeSpan.FromSeconds(2.5);

    /// <summary>Optional steps (more searches, edition roles, gap-filling) only start with at least this much time left.</summary>
    public TimeSpan MinTimeForRefinement { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>Explanations aren't attempted with less time left than this.</summary>
    public TimeSpan MinTimeForExplain { get; init; } = TimeSpan.FromMilliseconds(500);

    public int MaxResults { get; init; } = 5;
}

/// <summary>The search couldn't get candidates from the catalog within the time budget. The API turns this into a 504.</summary>
public sealed class SearchTimedOutException(string message, Exception? innerException = null) : Exception(message, innerException);
