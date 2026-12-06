using FindThatBook.Core.Domain;
using FindThatBook.Core.Parsing;

namespace FindThatBook.Core.Tests.Parsing;

public sealed class HypothesisGuardTests
{
    private static QueryHypothesis Literal(string? title, string? author, int? year = null, string[]? free = null, string[]? edition = null) =>
        new(title, author, year, edition ?? [], free ?? [], HypothesisKind.Literal);

    private static QueryHypothesis Inferred(string title, string author) => new(title, author, null, [], [], HypothesisKind.Inferred);

    [Fact]
    public void Literal_hypotheses_using_only_typed_words_are_kept()
    {
        var kept = HypothesisGuard.Enforce("tolkien hobbit illustrated deluxe 1937",
            [Literal("hobbit", "tolkien", 1937, edition: ["illustrated", "deluxe"])]);

        Assert.Single(kept);
    }

    [Fact]
    public void Typo_fixes_are_allowed() =>
        Assert.Single(HypothesisGuard.Enforce("tolkein hobit", [Literal("hobbit", "tolkien")]));

    [Fact]
    public void A_literal_hypothesis_that_adds_words_is_dropped()
    {
        // "mark huckleberry" → a literal title of "Adventures of Huckleberry Finn" adds words the user didn't type.
        var kept = HypothesisGuard.Enforce("mark huckleberry",
            [Literal("Adventures of Huckleberry Finn", "Mark Twain"), Literal("huckleberry", "mark"), Inferred("Adventures of Huckleberry Finn", "Mark Twain")]);

        Assert.Equal([HypothesisKind.Literal, HypothesisKind.Inferred], kept.Select(h => h.Kind));
        Assert.Equal("huckleberry", kept[0].Title);
    }

    [Fact]
    public void A_year_the_user_didnt_type_is_dropped() =>
        Assert.Empty(HypothesisGuard.Enforce("tolkien hobbit", [Literal("hobbit", "tolkien", 1937)]));

    [Fact]
    public void Limits_apply_and_empty_hypotheses_are_dropped()
    {
        var kept = HypothesisGuard.Enforce("austen bennet",
        [
            Literal(null, null),                                  // says nothing
            Literal(null, "austen", free: ["bennet"]),
            Literal("bennet", "austen"),
            Literal("bennet", null),
            Literal(null, "austen"),
            Inferred("Pride and Prejudice", "Jane Austen"),
            Inferred("Emma", "Jane Austen"),                      // a 2nd inferred: over the limit of 1
        ]);

        // 3 in total, and the inferred one keeps its slot even with 4 valid literals.
        Assert.Equal(HypothesisGuard.MaxHypotheses, kept.Count);
        Assert.Equal("Pride and Prejudice", kept[^1].Title);
        Assert.DoesNotContain(kept, h => h.Title == "Emma");
    }
}
