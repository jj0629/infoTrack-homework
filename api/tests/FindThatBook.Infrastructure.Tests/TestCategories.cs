namespace FindThatBook.Infrastructure.Tests;

/// <summary>
/// Trait values for grouping tests. Usage: [Trait(TestCategories.Key, TestCategories.Timing)].
/// Run only them:  dotnet test --project tests/FindThatBook.Infrastructure.Tests -- --filter-trait "Category=Timing"
/// Skip them:      dotnet test --project tests/FindThatBook.Infrastructure.Tests -- --filter-not-trait "Category=Timing"
/// </summary>
public static class TestCategories
{
    public const string Key = "Category";

    /// <summary>
    /// Depends on real elapsed time (delays, timeouts, rate limits). Bounds are generous, but a very
    /// slow or overloaded machine could still fail one; if so, a timing problem is the first suspect.
    /// </summary>
    public const string Timing = "Timing";
}
