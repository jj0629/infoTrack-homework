using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace FindThatBook.Core.Text;

/// <summary>
/// Turns titles and names into comparable forms. Used on both sides of every comparison:
/// the user's query and the catalog's data are both messy.
/// </summary>
public static class TextNormalizer
{
    private static readonly FrozenSet<string> LeadingArticles = FrozenSet.ToFrozenSet(["the", "a", "an"]);

    /// <summary>
    /// Words that carry no meaning for matching ("tale two cities" should match "A Tale of Two Cities").
    /// English only on purpose: "El hobbit" is a translation, and shouldn't count as an exact "Hobbit".
    /// </summary>
    public static readonly FrozenSet<string> Stopwords = FrozenSet.ToFrozenSet(
        ["a", "an", "the", "of", "and", "or", "in", "on", "at", "to", "for", "with", "by", "from"]);

    // A title's subtitle starts at the first of these (checked on the raw text, before punctuation is removed).
    private static readonly string[] SubtitleSeparators = [":", ";", " / ", ", or,", ", or "];

    /// <summary>
    /// Lowercase; strip accents; "&amp;" → "and"; drop apostrophes and periods (so "J.R.R." → "jrr",
    /// "Tolkien's" → "tolkiens"); other punctuation → space; join runs of single letters
    /// ("j r r tolkien" → "jrr tolkien"); collapse whitespace.
    /// </summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue; // the accent part of a decomposed letter: "ë" = "e" + "¨"
            }

            if (c == '&')
            {
                builder.Append(" and ");
            }
            else if (c is '\'' or '’' or '.')
            {
                // dropped without a space
            }
            else
            {
                builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
            }
        }

        return string.Join(' ', JoinSingleLetterRuns(builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>Normalized words of a text.</summary>
    public static IReadOnlyList<string> Tokens(string? text) =>
        Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Normalized words minus stopwords.</summary>
    public static IReadOnlyList<string> SignificantTokens(string? text) =>
        [.. Tokens(text).Where(token => !Stopwords.Contains(token))];

    /// <summary>
    /// The whole title in comparable form: bracketed notes such as "[adaptation]" removed,
    /// normalized, leading article dropped. "A Tale of Two Cities [adaptation]" → "tale of two cities".
    /// </summary>
    public static string TitleKey(string? title) => DropLeadingArticle(Normalize(RemoveBracketed(title, '[', ']')));

    /// <summary>
    /// The main title only: as <see cref="TitleKey"/>, but also without parenthesised notes and
    /// without the subtitle. "The Hobbit, or, There and Back Again" → "hobbit".
    /// </summary>
    public static string MainTitleKey(string? title)
    {
        var text = RemoveBracketed(RemoveBracketed(title, '[', ']'), '(', ')');
        foreach (var separator in SubtitleSeparators)
        {
            var index = text.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (index > 0)
            {
                text = text[..index];
            }
        }

        return DropLeadingArticle(Normalize(text));
    }

    private static string DropLeadingArticle(string normalized)
    {
        var space = normalized.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 && LeadingArticles.Contains(normalized[..space]) ? normalized[(space + 1)..] : normalized;
    }

    private static string RemoveBracketed(string? text, char open, char close)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var builder = new StringBuilder(text.Length);
        var depth = 0;
        foreach (var c in text)
        {
            if (c == open)
            {
                depth++;
            }
            else if (c == close && depth > 0)
            {
                depth--;
            }
            else if (depth == 0)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    // "j r r tolkien" → "jrr tolkien". Only runs of two or more, so "a tale" is left alone.
    private static IEnumerable<string> JoinSingleLetterRuns(string[] tokens)
    {
        var run = new StringBuilder();
        foreach (var token in tokens)
        {
            if (token.Length == 1 && char.IsLetter(token[0]))
            {
                run.Append(token);
                continue;
            }

            if (run.Length > 0)
            {
                yield return run.ToString();
                run.Clear();
            }

            yield return token;
        }

        if (run.Length > 0)
        {
            yield return run.ToString();
        }
    }
}
