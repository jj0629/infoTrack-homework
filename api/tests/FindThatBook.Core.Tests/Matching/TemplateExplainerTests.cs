using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;

namespace FindThatBook.Core.Tests.Matching;

public sealed class TemplateExplainerTests
{
    private static MatchFacts Facts(
        MatchTier tier = MatchTier.ExactTitlePrimaryAuthor,
        TitleMatch title = TitleMatch.Exact,
        AuthorMatch author = AuthorMatch.Primary,
        string? matched = "J.R.R. Tolkien",
        string? role = null,
        string[]? primary = null,
        Contributor[]? contributors = null,
        WorkVariant variant = WorkVariant.None,
        HypothesisKind kind = HypothesisKind.Literal,
        string[]? unmatched = null) =>
        new(tier, kind, title, author, "hobbit", "tolkien", matched, role, primary ?? ["J.R.R. Tolkien"],
            contributors ?? [], 1937, null, false, variant, 482, 0, unmatched ?? []);

    [Fact]
    public void Brief_example_shape() =>
        Assert.Equal(
            "Exact title match; J.R.R. Tolkien is the primary author; Charles Dixon listed as adaptor.",
            TemplateExplainer.Explain(Facts(contributors: [new("Charles Dixon", "adaptor")])));

    [Fact]
    public void Contributor_match_names_the_role_and_the_real_author() =>
        Assert.Equal(
            "Exact title match; Charles Dixon is listed as an adaptor, not the author; J.R.R. Tolkien is the primary author.",
            TemplateExplainer.Explain(Facts(MatchTier.ExactTitleContributor, author: AuthorMatch.Contributor, matched: "Charles Dixon", role: "adaptor",
                contributors: [new("Charles Dixon", "adaptor")])));

    [Fact]
    public void Variants_and_inferred_matches_say_so() =>
        Assert.Equal(
            "Inferred from your query; exact title match; J.R.R. Tolkien is the primary author; ranked lower because it's a collection.",
            TemplateExplainer.Explain(Facts(kind: HypothesisKind.Inferred, variant: WorkVariant.Collection)));

    [Fact]
    public void Unmatched_words_are_called_out() =>
        Assert.Contains("\"bennet\" didn't match this book",
            TemplateExplainer.Explain(Facts(MatchTier.Weak, unmatched: ["bennet"])));

    [Fact]
    public void Every_explanation_is_one_short_sentence()
    {
        // A name without initials, so ". " can only mean a sentence break.
        var text = TemplateExplainer.Explain(Facts(matched: "Charles Dickens", primary: ["Charles Dickens"], contributors:
            [new("Charles Dixon", "adaptor"), new("Sean Deming", "adaptor"), new("David Wenzel", "illustrator"), new("Someone", "editor")]));

        Assert.EndsWith(".", text);
        Assert.Single(text.Split(". "));
        Assert.True(text.Split(' ').Length <= 30, text);
    }
}
