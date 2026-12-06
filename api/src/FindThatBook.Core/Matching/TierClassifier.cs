using FindThatBook.Core.Domain;
using FindThatBook.Core.Text;

namespace FindThatBook.Core.Matching;

/// <summary>Decides which tier a work falls into for one hypothesis, and records the facts behind it.</summary>
public static class TierClassifier
{
    /// <summary>Returns null when the work has no real connection to the hypothesis (e.g. keyword-search noise).</summary>
    public static MatchFacts? Classify(ResolvedWork work, QueryHypothesis hypothesis)
    {
        var (queryTitle, queryAuthor, unmatched) = AttributeWords(work, hypothesis);
        var titleMatch = MatchTitle(work, queryTitle);
        var (authorMatch, person, role) = MatchAuthor(work, queryAuthor);

        MatchTier? tier = (titleMatch, authorMatch) switch
        {
            (TitleMatch.Exact, AuthorMatch.Primary or AuthorMatch.NotGiven) => MatchTier.ExactTitlePrimaryAuthor,
            (TitleMatch.Exact, AuthorMatch.Contributor) => MatchTier.ExactTitleContributor,
            (TitleMatch.Near, AuthorMatch.Primary or AuthorMatch.Contributor or AuthorMatch.NotGiven) => MatchTier.NearTitle,
            (TitleMatch.Exact or TitleMatch.Near, AuthorMatch.Conflict) => MatchTier.Weak,
            (TitleMatch.NotGiven, AuthorMatch.Primary) => MatchTier.AuthorOnly,
            (TitleMatch.NotGiven, AuthorMatch.Contributor) => MatchTier.Weak,
            (TitleMatch.None, AuthorMatch.Primary or AuthorMatch.Contributor) => MatchTier.Weak, // another book by them
            _ => null, // nothing in the query connects to this work
        };

        if (tier is null)
        {
            return null;
        }

        // Words the user typed that this work doesn't explain make it a weak match at best.
        if (unmatched.Count > 0)
        {
            tier = MatchTier.Weak;
        }

        return new MatchFacts(
            tier.Value,
            hypothesis.Kind,
            titleMatch,
            authorMatch,
            queryTitle,
            queryAuthor,
            person,
            role,
            [.. work.PrimaryAuthors.Select(a => a.Name)],
            work.Contributors,
            work.Work.FirstPublishYear,
            hypothesis.Year,
            hypothesis.Year is not null && hypothesis.Year == work.Work.FirstPublishYear,
            work.Variant,
            work.Work.EditionCount,
            work.MergedDuplicateRecords,
            unmatched);
    }

    /// <summary>
    /// Free terms (words not yet classified) are assigned per work: a word matching one of the work's
    /// people counts as author, a word in its title counts as title, anything else is unmatched.
    /// Stopwords are never "unmatched". Only fills in what the hypothesis left empty.
    /// </summary>
    private static (string? Title, string? Author, IReadOnlyList<string> Unmatched) AttributeWords(ResolvedWork work, QueryHypothesis hypothesis)
    {
        if (hypothesis.FreeTerms.Count == 0)
        {
            return (hypothesis.Title, hypothesis.Author, []);
        }

        var nameWords = work.PrimaryAuthors.Select(a => a.Name).Concat(work.Contributors.Select(c => c.Name))
            .SelectMany(TextNormalizer.Tokens).ToList();
        var titleWords = new List<string>();
        var authorWords = new List<string>();
        var unmatched = new List<string>();

        foreach (var term in hypothesis.FreeTerms.SelectMany(TextNormalizer.Tokens))
        {
            if (hypothesis.Author is null && !TextNormalizer.Stopwords.Contains(term) && FuzzyMatch.ContainsWord(nameWords, term))
            {
                authorWords.Add(term);
            }
            else if (hypothesis.Title is null && FuzzyMatch.ContainsWord(work.TitleWords, term))
            {
                titleWords.Add(term);
            }
            else if (!TextNormalizer.Stopwords.Contains(term))
            {
                unmatched.Add(term);
            }
        }

        return (
            hypothesis.Title ?? (titleWords.Count > 0 ? string.Join(' ', titleWords) : null),
            hypothesis.Author ?? (authorWords.Count > 0 ? string.Join(' ', authorWords) : null),
            unmatched);
    }

    private static TitleMatch MatchTitle(ResolvedWork work, string? queryTitle)
    {
        var significant = TextNormalizer.SignificantTokens(queryTitle);
        if (significant.Count == 0)
        {
            return TitleMatch.NotGiven;
        }

        // Exact = the same significant words in the same order, so stopwords don't matter:
        // "tale two cities" = "A Tale of Two Cities". One-letter typos are allowed per word.
        if (SameWords(significant, work.TitleSignificantWords) || SameWords(significant, work.MainTitleSignificantWords))
        {
            return TitleMatch.Exact;
        }

        return significant.All(word => FuzzyMatch.ContainsWord(work.TitleWords, word)) ? TitleMatch.Near : TitleMatch.None;
    }

    private static bool SameWords(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        a.Count == b.Count && a.Zip(b).All(pair => FuzzyMatch.WordsMatch(pair.First, pair.Second));

    /// <summary>The named author matches a person when every word of the name appears in that person's name.</summary>
    private static (AuthorMatch Match, string? Person, string? Role) MatchAuthor(ResolvedWork work, string? queryAuthor)
    {
        var words = TextNormalizer.Tokens(queryAuthor);
        if (words.Count == 0)
        {
            return (AuthorMatch.NotGiven, null, null);
        }

        bool Named(string name)
        {
            var nameWords = TextNormalizer.Tokens(name);
            return words.All(word => FuzzyMatch.ContainsWord(nameWords, word));
        }

        if (work.PrimaryAuthors.FirstOrDefault(a => Named(a.Name)) is { } author)
        {
            return (AuthorMatch.Primary, author.Name, null);
        }

        if (work.Contributors.FirstOrDefault(c => Named(c.Name)) is { } contributor)
        {
            return (AuthorMatch.Contributor, contributor.Name, contributor.Role);
        }

        return (AuthorMatch.Conflict, null, null);
    }
}
