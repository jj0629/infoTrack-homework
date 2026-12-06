using FindThatBook.Core.Domain;
using FindThatBook.Infrastructure.OpenLibrary;

namespace FindThatBook.Infrastructure.Tests.OpenLibrary;

public sealed class OpenLibraryMapperTests
{
    [Fact]
    public void Real_by_statement_from_the_hobbit_graphic_novel() =>
        Assert.Equal(
            [new EditionContributor("David Wenzel", "Illustrator"), new("Charles Dixon", "Adaptation"), new("Sean Deming", "Adaptation")],
            ByStatementParser.Parse("J.R.R. Tolkien ; illustrated by David Wenzel ; adapted by Charles Dixon with Sean Deming"));

    [Theory]
    [InlineData("edited by Ann Lee and Bo Chan.", "Editor", new[] { "Ann Lee", "Bo Chan" })]
    [InlineData("Translated by Edith Grossman", "Translator", new[] { "Edith Grossman" })]
    [InlineData("with an introduction by Zadie Smith", "Introduction", new[] { "Zadie Smith" })]
    public void By_statement_phrasings(string statement, string role, string[] names) =>
        Assert.Equal(names.Select(n => new EditionContributor(n, role)), ByStatementParser.Parse(statement));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Charles Dickens")]                                  // just the author, no roles
    [InlineData("Charles Dickens ; Ralph Mowat gai xie ; Yang Xueyi yi")] // not English: no guesses
    public void By_statements_without_roles_yield_nothing(string? statement) =>
        Assert.Empty(ByStatementParser.Parse(statement));

    [Fact]
    public void A_search_result_without_a_key_or_title_is_skipped()
    {
        Assert.Null(OpenLibraryMapper.ToCatalogWork(new SearchDoc(null, "Title", null, null, null, null, null, null)));
        Assert.Null(OpenLibraryMapper.ToCatalogWork(new SearchDoc("/works/OL1W", " ", null, null, null, null, null, null)));
    }

    [Fact]
    public void Missing_optional_fields_get_safe_defaults()
    {
        var work = OpenLibraryMapper.ToCatalogWork(new SearchDoc("/works/OL1W", " Title ", " ", null, null, null, -1, null))!;

        Assert.Equal(new CatalogWork("OL1W", "Title", null, work.Authors, null, 0, null), work);
        Assert.Empty(work.Authors);
    }

    [Theory]
    [InlineData("January 1938", 1938)]
    [InlineData("c1905?", null)]       // no word boundary before the year: not trusted
    [InlineData("1905?", 1905)]
    [InlineData("Unknown", null)]
    [InlineData(null, null)]
    public void Year_from_a_free_text_date(string? date, int? expected) =>
        Assert.Equal(expected, OpenLibraryMapper.YearIn(date));
}
