using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Parsing;
using static FindThatBook.Core.Tests.Fixtures.OpenLibraryFixtures;

namespace FindThatBook.Core.Tests.Matching;

/// <summary>
/// The brief's example queries (plus two edge cases) against real Open Library data. Each case gives
/// the hypotheses Gemini would produce and the searches the pipeline would run; most also run through
/// the no-AI fallback parser to show the app still finds the book when Gemini is down.
/// </summary>
public sealed class GoldenQueryTests
{
    private static QueryHypothesis Literal(string? title = null, string? author = null, int? year = null, string[]? free = null) =>
        new(title, author, year, [], free ?? [], HypothesisKind.Literal);

    private static QueryHypothesis Inferred(string title, string author) =>
        new(title, author, null, [], [], HypothesisKind.Inferred);

    [Fact]
    public void Tolkien_hobbit_illustrated_deluxe_1937()
    {
        var works = Works("search_title-hobbit_author-tolkien", "search_q-tolkien-hobbit-illustrated-deluxe-1937");
        var results = BookMatcher.Rank([Literal("hobbit", "tolkien", 1937)], works, Roles("OL219602W"));

        var top = results[0];
        Assert.Equal("OL27482W", top.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, top.Tier);
        Assert.True(top.Facts.YearMatched);
        Assert.Equal("Exact title match; J.R.R. Tolkien is the primary author; first published in 1937, matching your year.", top.Explanation);

        // The graphic novel: same title, Tolkien primary even though Dixon is listed first on the work.
        var graphicNovel = results[1];
        Assert.Equal("OL219602W", graphicNovel.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, graphicNovel.Tier);
        Assert.Equal(["J.R.R. Tolkien"], graphicNovel.PrimaryAuthors.Select(a => a.Name));
        Assert.Contains(new Contributor("Charles Dixon", "adaptor"), graphicNovel.Contributors);
        Assert.Contains(new Contributor("David Wenzel", "illustrator"), graphicNovel.Contributors);
        Assert.Contains("Charles Dixon and Sean Deming listed as adaptors", graphicNovel.Explanation);
    }

    [Fact]
    public void Tolkien_hobbit_without_ai()
    {
        var works = Works("search_q-tolkien-hobbit-illustrated-deluxe-1937", "search_title-hobbit");
        var hypothesis = FallbackQueryParser.Parse("tolkien hobbit illustrated deluxe 1937");

        var top = BookMatcher.Rank([hypothesis], works)[0];

        Assert.Equal("OL27482W", top.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, top.Tier);
    }

    [Fact]
    public void Hobbit_dixon_is_exact_title_with_a_contributor()
    {
        var works = Works("search_title-hobbit_author-dixon", "search_q-hobbit-dixon");
        var results = BookMatcher.Rank([Literal("hobbit", "dixon")], works, Roles("OL219602W"));

        var top = results[0];
        Assert.Equal("OL219602W", top.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitleContributor, top.Tier);
        Assert.Equal("Charles Dixon", top.Facts.MatchedPerson);
        Assert.Equal("adaptor", top.Facts.MatchedPersonRole);
        Assert.StartsWith("Exact title match; Charles Dixon is listed as an adaptor, not the author; J.R.R. Tolkien is the primary author", top.Explanation);

        // The Dixon-only fragment record of the same graphic novel was merged into it.
        Assert.DoesNotContain(results, r => r.Work.WorkKey == "OL19622663W");
        Assert.Equal(1, top.Facts.MergedDuplicateRecords);
    }

    [Fact]
    public void Hobbit_dickens_flags_the_author_conflict_and_drops_noise()
    {
        var works = Works("search_title-hobbit_author-dickens", "search_q-hobbit-dickens", "search_title-hobbit");
        var results = BookMatcher.Rank([Literal("hobbit", "dickens")], works);

        var top = results[0];
        Assert.Equal("OL27482W", top.Work.WorkKey);
        Assert.Equal(MatchTier.Weak, top.Tier);
        Assert.Equal(AuthorMatch.Conflict, top.Facts.AuthorMatch);
        Assert.Contains("but it's by J.R.R. Tolkien, not \"dickens\"", top.Explanation);

        // Keyword-search noise with no connection to the query is dropped.
        Assert.DoesNotContain(results, r => r.Work.Title == "American Film");
    }

    [Fact]
    public void Dickens_returns_his_most_published_works()
    {
        var works = Works("search_author-dickens_sort-editions", "search_q-dickens");
        var results = BookMatcher.Rank([Literal(author: "dickens")], works);

        Assert.Equal(5, results.Count);
        Assert.All(results, r => Assert.Equal(MatchTier.AuthorOnly, r.Tier));
        Assert.Equal("A Christmas Carol", results[0].Work.Title);
        Assert.Equal("One of Charles Dickens's most widely published works (3,196 editions).", results[0].Explanation);
        Assert.DoesNotContain(results, r => r.Work.Title == "The Moonstone"); // by Wilkie Collins
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Tale_two_cities_ignores_missing_small_words(bool withoutAi)
    {
        var works = Works("search_title-tale-two-cities", "search_q-tale-two-cities");
        var hypothesis = withoutAi ? FallbackQueryParser.Parse("tale two cities") : Literal("tale two cities");

        var results = BookMatcher.Rank([hypothesis], works);

        // Stopwords don't count, so Dickens is an exact title match. So is an obscure 1977 book
        // literally titled "A tale two cities"; Dickens wins on editions (2,059 vs 1).
        // A second "A Tale Of Two Cities" filed under a duplicate Charles Dickens author record is merged.
        var top = results[0];
        Assert.Equal("OL8193465W", top.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, top.Tier);
        Assert.Equal("Exact title match; Charles Dickens is the primary author.", top.Explanation);
        Assert.Equal("OL12878619W", results[1].Work.WorkKey);
        Assert.DoesNotContain(results, r => r.Work.WorkKey == "OL45020533W");

        // "Tale of Two Cities" (no article) and a Dickens-only "[adaptation]" record are duplicates.
        Assert.DoesNotContain(results, r => r.Work.WorkKey is "OL40490296W" or "OL14869647W");
        // An adaptation with an extra author stays, but ranks below the book itself.
        var adaptation = Assert.Single(results, r => r.Work.WorkKey == "OL14926865W");
        Assert.Equal(WorkVariant.Adaptation, adaptation.Facts.Variant);
    }

    [Fact]
    public void Huckleberry_twain_is_a_near_title_match()
    {
        var works = Works("search_title-huckleberry_author-mark");
        var top = BookMatcher.Rank([Literal("huckleberry", "twain")], works)[0];

        Assert.Equal("OL53908W", top.Work.WorkKey);
        Assert.Equal(MatchTier.NearTitle, top.Tier);
        Assert.Equal("Title contains \"huckleberry\"; Mark Twain is the primary author.", top.Explanation);
    }

    [Fact]
    public void Mark_huckleberry_with_an_inferred_title()
    {
        var works = Works("search_title-huckleberry_author-mark", "search_q-mark-huckleberry", "search_title-adventures-of-huckleberry-finn_author-mark-twain");
        var hypotheses = new[] { Literal("huckleberry", "mark"), Inferred("Adventures of Huckleberry Finn", "Mark Twain") };

        var top = BookMatcher.Rank(hypotheses, works)[0];

        Assert.Equal("OL53908W", top.Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, top.Tier);
        Assert.Equal(HypothesisKind.Inferred, top.Facts.HypothesisKind);
        Assert.StartsWith("Inferred from your query; exact title match; Mark Twain is the primary author", top.Explanation);
    }

    [Fact]
    public void Mark_huckleberry_without_ai()
    {
        var works = Works("search_q-mark-huckleberry");
        var results = BookMatcher.Rank([FallbackQueryParser.Parse("mark huckleberry")], works, maxResults: 20);

        Assert.Equal("OL53908W", results[0].Work.WorkKey);
        Assert.Equal(MatchTier.NearTitle, results[0].Tier);
        // Tom Sawyer is by Mark Twain, but "huckleberry" isn't in its title.
        Assert.Equal(MatchTier.Weak, Assert.Single(results, r => r.Work.Title == "The Adventures of Tom Sawyer").Tier);
    }

    [Fact]
    public void Austen_bennet_infers_pride_and_prejudice_from_a_character()
    {
        var works = Works("search_q-austen-bennet", "search_author-austen_sort-editions", "search_title-pride-and-prejudice_author-jane-austen");
        var hypotheses = new[] { Literal(author: "austen", free: ["bennet"]), Inferred("Pride and Prejudice", "Jane Austen") };

        var results = BookMatcher.Rank(hypotheses, works);

        Assert.Equal("OL66554W", results[0].Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, results[0].Tier);
        Assert.Equal(HypothesisKind.Inferred, results[0].Facts.HypothesisKind);
        Assert.DoesNotContain(results, r => r.Work.WorkKey == "OL15165350W"); // duplicate record merged
    }

    [Fact]
    public void Twilight_meyer()
    {
        var works = Works("search_title-twilight_author-meyer", "search_q-twilight-meyer");
        var results = BookMatcher.Rank([Literal("twilight", "meyer")], works);

        Assert.Equal("OL5720023W", results[0].Work.WorkKey);
        Assert.Equal(MatchTier.ExactTitlePrimaryAuthor, results[0].Tier);
        Assert.DoesNotContain(results, r => r.Work.WorkKey == "OL17538031W"); // duplicate "Twilight" record
    }

    [Fact]
    public void Results_are_capped_and_ordered_by_tier()
    {
        var works = Works("search_title-hobbit_author-tolkien", "search_title-hobbit");
        var results = BookMatcher.Rank([Literal("hobbit", "tolkien")], works);

        Assert.Equal(BookMatcher.DefaultMaxResults, results.Count);
        Assert.Equal(results.Select(r => r.Tier).Order(), results.Select(r => r.Tier));
    }
}
