namespace FindThatBook.Core.Ports;

public enum DependencyState
{
    Live,
    NoConnection,

    /// <summary>Not set up (e.g. no Gemini API key): the app runs without it.</summary>
    NotConfigured,
}

/// <summary>
/// Checks whether an outside service is reachable right now, bypassing caches. Probes should be cheap
/// (no AI generation, a one-result search) because the status display polls them.
/// </summary>
public interface IDependencyProbe
{
    /// <summary>Short machine name, e.g. "gemini" or "open_library".</summary>
    string Name { get; }

    /// <summary>Never throws for an outage: returns <see cref="DependencyState.NoConnection"/> instead.</summary>
    Task<DependencyState> CheckAsync(CancellationToken cancellationToken);
}
