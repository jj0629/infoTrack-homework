using System.Collections.Frozen;
using System.Globalization;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Text;

namespace FindThatBook.Core.Parsing;

/// <summary>
/// Understands a query without AI, for when Gemini is unavailable. It can't tell titles from authors,
/// so it only pulls out a year and edition words and leaves the rest as free terms; the matcher then
/// works out per candidate which words are title and which are author.
/// </summary>
public static class FallbackQueryParser
{
    /// <summary>Words that describe an edition, not a work. Results are works, so these never affect matching.</summary>
    public static readonly FrozenSet<string> EditionWords = FrozenSet.ToFrozenSet(
    [
        "illustrated", "illustration", "illustrations", "deluxe", "edition", "editions", "hardcover", "hardback",
        "paperback", "softcover", "ebook", "kindle", "audiobook", "unabridged", "abridged", "annotated",
        "anniversary", "collectors", "signed", "reprint", "boxed",
    ]);

    private const int EarliestYear = 1400;

    public static QueryHypothesis Parse(string query)
    {
        int? year = null;
        var editionWords = new List<string>();
        var terms = new List<string>();
        var latestYear = DateTime.UtcNow.Year + 1;

        foreach (var token in TextNormalizer.Tokens(query))
        {
            if (year is null && token.Length == 4
                && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number >= EarliestYear && number <= latestYear)
            {
                year = number;
            }
            else if (EditionWords.Contains(token))
            {
                editionWords.Add(token);
            }
            else
            {
                terms.Add(token);
            }
        }

        return new QueryHypothesis(null, null, year, editionWords, terms, HypothesisKind.Literal);
    }
}
