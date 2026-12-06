using FindThatBook.Core.Domain;
using FindThatBook.Core.Parsing;

namespace FindThatBook.Core.Tests.Parsing;

public sealed class FallbackQueryParserTests
{
    [Fact]
    public void Pulls_out_the_year_and_edition_words_and_leaves_the_rest_as_free_terms()
    {
        var hypothesis = FallbackQueryParser.Parse("Tolkien HOBBIT illustrated deluxe 1937");

        Assert.Null(hypothesis.Title);
        Assert.Null(hypothesis.Author);
        Assert.Equal(1937, hypothesis.Year);
        Assert.Equal(["illustrated", "deluxe"], hypothesis.EditionKeywords);
        Assert.Equal(["tolkien", "hobbit"], hypothesis.FreeTerms);
        Assert.Equal(HypothesisKind.Literal, hypothesis.Kind);
    }

    [Theory]
    [InlineData("catch 22", null)]          // not a year
    [InlineData("1984 orwell", 1984)]       // a year (and a title); it stays out of the free terms
    [InlineData("3000 leagues", null)]      // in the future
    public void Years(string query, int? expected) =>
        Assert.Equal(expected, FallbackQueryParser.Parse(query).Year);

    [Fact]
    public void Empty_query_gives_an_empty_hypothesis()
    {
        var hypothesis = FallbackQueryParser.Parse("  ");
        Assert.Empty(hypothesis.FreeTerms);
        Assert.Null(hypothesis.Year);
    }
}
