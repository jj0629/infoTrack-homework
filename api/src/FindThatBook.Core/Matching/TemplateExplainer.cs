using System.Globalization;
using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Matching;

/// <summary>
/// Writes the one-sentence "why this book" from match facts, without AI. Used when Gemini is
/// unavailable, and for any Gemini explanation that fails validation. Every clause comes from a fact.
/// Example: "Exact title match; J.R.R. Tolkien is the primary author; Charles Dixon and Sean Deming listed as adaptors."
/// </summary>
public static class TemplateExplainer
{
    private const int MaxContributorRoles = 2;

    public static string Explain(MatchFacts facts)
    {
        var clauses = new List<string>();

        if (facts.HypothesisKind == HypothesisKind.Inferred)
        {
            clauses.Add("Inferred from your query");
        }

        clauses.AddRange(TitleClause(facts));
        clauses.AddRange(AuthorClauses(facts));
        clauses.AddRange(ContributorClauses(facts));

        if (facts.YearMatched)
        {
            clauses.Add($"first published in {facts.FirstPublishYear}, matching your year");
        }

        if (facts.UnmatchedTerms.Count > 0)
        {
            clauses.Add($"\"{string.Join(' ', facts.UnmatchedTerms)}\" didn't match this book");
        }

        clauses.AddRange(VariantClause(facts.Variant));

        var sentence = string.Join("; ", clauses);
        return sentence.Length == 0 ? "Found by keyword search." : char.ToUpperInvariant(sentence[0]) + sentence[1..] + ".";
    }

    private static IEnumerable<string> TitleClause(MatchFacts facts) => facts.TitleMatch switch
    {
        TitleMatch.Exact => ["exact title match"],
        TitleMatch.Near => [$"title contains \"{facts.QueryTitle}\""],
        TitleMatch.None => [$"title doesn't match \"{facts.QueryTitle}\""],
        _ => [],
    };

    private static IEnumerable<string> AuthorClauses(MatchFacts facts)
    {
        var primary = JoinNames(facts.PrimaryAuthors);
        var isAre = facts.PrimaryAuthors.Count > 1 ? "are the primary authors" : "is the primary author";

        switch (facts.AuthorMatch)
        {
            case AuthorMatch.Primary when facts.Tier == MatchTier.AuthorOnly:
                yield return $"one of {facts.MatchedPerson}'s most widely published works ({facts.EditionCount.ToString("N0", CultureInfo.InvariantCulture)} editions)";
                break;
            case AuthorMatch.Primary:
                yield return facts.PrimaryAuthors.Count > 1
                    ? $"{facts.MatchedPerson} is a primary author"
                    : $"{facts.MatchedPerson} is the primary author";
                break;
            case AuthorMatch.Contributor:
                yield return $"{facts.MatchedPerson} is listed as {WithArticle(facts.MatchedPersonRole ?? "contributor")}, not the author";
                if (primary.Length > 0)
                {
                    yield return $"{primary} {isAre}";
                }

                break;
            case AuthorMatch.Conflict:
                yield return primary.Length > 0
                    ? $"but it's by {primary}, not \"{facts.QueryAuthor}\""
                    : $"\"{facts.QueryAuthor}\" isn't credited on it";
                break;
            case AuthorMatch.NotGiven when primary.Length > 0:
                yield return $"{primary} {isAre}";
                break;
        }
    }

    /// <summary>"Charles Dixon and Sean Deming listed as adaptors", at most two roles, skipping the matched person.</summary>
    private static IEnumerable<string> ContributorClauses(MatchFacts facts) =>
        facts.Contributors
            .Where(c => c.Name != facts.MatchedPerson)
            .GroupBy(c => c.Role ?? "contributor")
            .Take(MaxContributorRoles)
            .Select(g => $"{JoinNames([.. g.Select(c => c.Name)])} listed as {(g.Count() > 1 ? g.Key + "s" : g.Key)}");

    private static IEnumerable<string> VariantClause(WorkVariant variant) => variant switch
    {
        WorkVariant.Collection => ["ranked lower because it's a collection"],
        WorkVariant.Adaptation => ["ranked lower because it's an adaptation"],
        WorkVariant.StudyGuide => ["ranked lower because it's a study guide"],
        _ => [],
    };

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    private static string WithArticle(string role) =>
        ("aeiou".Contains(role[0], StringComparison.Ordinal) ? "an " : "a ") + role;
}
