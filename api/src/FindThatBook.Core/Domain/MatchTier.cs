namespace FindThatBook.Core.Domain;

/// <summary>How strongly a work matches a query. Lower is stronger; results are ordered by tier first.</summary>
public enum MatchTier
{
    /// <summary>Exact title, and the named author is a primary author (or no author was named).</summary>
    ExactTitlePrimaryAuthor = 1,

    /// <summary>Exact title, but the named person is only a contributor (illustrator, editor, adaptor…).</summary>
    ExactTitleContributor = 2,

    /// <summary>Every significant title word appears in the work's title, and the author matches (or none was named).</summary>
    NearTitle = 3,

    /// <summary>No title in the query; one of the named author's most widely published works.</summary>
    AuthorOnly = 4,

    /// <summary>Keyword hits only, or the title matches but the named author conflicts.</summary>
    Weak = 5,
}

/// <summary>A tier as described to users (the ranking-rules ladder) and in the API.</summary>
public sealed record TierDefinition(MatchTier Tier, string Label, string Description, string ExampleQuery, string ExampleOutcome);

/// <summary>The single source of truth for how tiers are described. Served by GET /api/ranking-rules.</summary>
public static class TierDefinitions
{
    public static IReadOnlyList<TierDefinition> All { get; } =
    [
        new(MatchTier.ExactTitlePrimaryAuthor, "Exact title + primary author",
            "The title matches exactly (ignoring case, punctuation, small words like \"the\" and \"of\", and subtitles), and the author you named is a primary author of the work, or you named no author.",
            "tolkien hobbit", "The Hobbit (1937), J.R.R. Tolkien"),
        new(MatchTier.ExactTitleContributor, "Exact title + contributor",
            "The title matches exactly, but the person you named is only a contributor to the work, such as an illustrator, editor or adaptor.",
            "hobbit dixon", "The Hobbit graphic novel: Dixon is the adaptor, Tolkien the author"),
        new(MatchTier.NearTitle, "Near title + author",
            "Every meaningful word of your title appears in the book's title (one-letter typos allowed), and the author matches or you named none.",
            "huckleberry twain", "Adventures of Huckleberry Finn, Mark Twain"),
        new(MatchTier.AuthorOnly, "Author only",
            "You named an author but no title, so these are that author's most widely published works.",
            "dickens", "Charles Dickens's most widely published works"),
        new(MatchTier.Weak, "Weak match",
            "Found by keyword search only, or the title matches but the author you named didn't write it.",
            "hobbit dickens", "The Hobbit, flagged because Dickens didn't write it"),
    ];

    /// <summary>Within a tier, results are ordered by these rules, in this order.</summary>
    public static IReadOnlyList<string> WithinTierOrder { get; } =
    [
        "Literal matches before inferred ones",
        "A matching publication year",
        "Collections, adaptations and study guides last",
        "Most editions (most widely published) first",
    ];
}
