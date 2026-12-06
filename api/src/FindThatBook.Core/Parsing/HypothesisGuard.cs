using FindThatBook.Core.Domain;
using FindThatBook.Core.Text;

namespace FindThatBook.Core.Parsing;

/// <summary>
/// Enforces the "no expansion" rule on AI output, in code rather than by trusting the prompt:
/// a literal hypothesis may only use words the user typed (one-letter typo fixes allowed).
/// Extra words could turn a good search into a false match, so such hypotheses are dropped.
/// </summary>
public static class HypothesisGuard
{
    public const int MaxHypotheses = 3;
    public const int MaxInferred = 1;

    public static IReadOnlyList<QueryHypothesis> Enforce(string query, IEnumerable<QueryHypothesis> hypotheses)
    {
        var typed = TextNormalizer.Tokens(query);
        bool Typed(string? text) => TextNormalizer.Tokens(text).All(word => FuzzyMatch.ContainsWord(typed, word));

        var literal = hypotheses
            .Where(h => h.Kind == HypothesisKind.Literal)
            .Where(h => Typed(h.Title) && Typed(h.Author) && h.FreeTerms.All(Typed) && h.EditionKeywords.All(Typed))
            .Where(h => h.Year is null || typed.Contains(h.Year.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .Where(h => !string.IsNullOrWhiteSpace(h.Title) || !string.IsNullOrWhiteSpace(h.Author) || h.FreeTerms.Count > 0);

        var inferred = hypotheses
            .Where(h => h.Kind == HypothesisKind.Inferred && !string.IsNullOrWhiteSpace(h.Title))
            .Take(MaxInferred)
            .ToList();

        // Keep a slot for the inferred hypothesis: it's often the most useful one ("austen bennet").
        return [.. literal.Take(MaxHypotheses - inferred.Count).Concat(inferred)];
    }
}
