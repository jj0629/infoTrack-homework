using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;

namespace FindThatBook.Core.Tests.Matching;

public sealed class WorkResolverTests
{
    private static readonly CatalogAuthor Tolkien = new("OL26320A", "J.R.R. Tolkien");
    private static readonly CatalogAuthor Dixon = new("OL2453782A", "Charles Dixon");

    private static CatalogWork Work(string key, string title, int editions, params CatalogAuthor[] authors) =>
        new(key, title, null, authors, null, editions, null);

    [Fact]
    public void A_record_whose_authors_are_all_on_a_bigger_record_is_merged()
    {
        var resolved = WorkResolver.Resolve(
        [
            Work("W1", "The Hobbit", 10, Dixon, Tolkien),
            Work("W2", "The Hobbit", 1, Dixon),             // fragment: Dixon only
        ]);

        var kept = Assert.Single(resolved);
        Assert.Equal("W1", kept.Work.WorkKey);
        Assert.Equal(1, kept.MergedDuplicateRecords);
    }

    [Fact]
    public void A_record_with_an_extra_author_is_not_merged_into_the_original()
    {
        var resolved = WorkResolver.Resolve(
        [
            Work("W1", "The Hobbit", 482, Tolkien),
            Work("W2", "The Hobbit", 10, Dixon, Tolkien),   // adaptation: keeps its own identity
        ]);

        Assert.Equal(2, resolved.Count);
    }

    [Fact]
    public void Authors_on_the_canonical_work_are_primary_the_rest_are_contributors()
    {
        var resolved = WorkResolver.Resolve(
            [Work("W1", "The Hobbit", 482, Tolkien), Work("W2", "The Hobbit", 10, Dixon, Tolkien)],
            new Dictionary<string, IReadOnlyList<EditionContributor>>
            {
                ["W2"] = [new("Charles Dixon", "Adaptation"), new("David Wenzel", "Illustrator")],
            });

        var adaptation = resolved.Single(r => r.Work.WorkKey == "W2");
        Assert.Equal([Tolkien], adaptation.PrimaryAuthors);
        Assert.Equal([new Contributor("Charles Dixon", "adaptor"), new Contributor("David Wenzel", "illustrator")], adaptation.Contributors);
    }

    [Fact]
    public void A_same_titled_book_by_someone_else_keeps_its_own_primary_author()
    {
        var fisher = new CatalogAuthor("OL1A", "Jude Fisher");
        var resolved = WorkResolver.Resolve([Work("W1", "The Hobbit", 482, Tolkien), Work("W2", "The Hobbit", 7, fisher)]);

        Assert.Equal([fisher], resolved.Single(r => r.Work.WorkKey == "W2").PrimaryAuthors);
    }

    [Fact]
    public void Duplicate_author_records_with_the_same_name_count_as_one_person()
    {
        var dickens = new CatalogAuthor("OL24638A", "Charles Dickens");
        var dickensAgain = new CatalogAuthor("OL13244952A", "Charles Dickens");

        var resolved = WorkResolver.Resolve(
            [Work("W1", "A Tale of Two Cities", 2059, dickens), Work("W2", "A Tale Of Two Cities", 12, dickensAgain)]);

        Assert.Equal("W1", Assert.Single(resolved).Work.WorkKey);
    }

    [Theory]
    [InlineData("The Hobbit & The Lord of the Rings [collection/set]", null, WorkVariant.Collection)]
    [InlineData("Novels (Emma / Persuasion)", null, WorkVariant.Collection)]
    [InlineData("The Twilight Collection (Twilight)", null, WorkVariant.Collection)]
    [InlineData("Recollections of a Lifetime", null, WorkVariant.None)]             // "collection" as a whole word only
    [InlineData("A Tale of Two Cities [adaptation]", null, WorkVariant.Adaptation)]
    [InlineData("Study Guide: The Personal Librarian", null, WorkVariant.StudyGuide)]
    [InlineData("A Tale of Two Cities", "SparkNotes", WorkVariant.StudyGuide)]      // publisher listed as author
    [InlineData("The Hobbit", "J.R.R. Tolkien", WorkVariant.None)]
    public void Variants(string title, string? author, WorkVariant expected) =>
        Assert.Equal(expected, WorkVariants.Detect(title, null, author is null ? null : [author]));

    [Theory]
    [InlineData("Adaptation", "adaptor")]
    [InlineData("Illustrator", "illustrator")]
    [InlineData("Illustrations", "illustrator")]
    [InlineData("Translated by", "translator")]
    [InlineData("Editor", "editor")]
    [InlineData("Foreword", "introduction author")]
    [InlineData("Cover designer", "cover designer")]
    public void Contributor_roles(string role, string expected) =>
        Assert.Equal(expected, ContributorRoles.Normalize(role));
}
