using System.Text;

namespace FindThatBook.Core.Parsing;

/// <summary>
/// Cleans a raw query before anything else sees it: removes control and invisible formatting
/// characters, collapses whitespace, and enforces the length limit. The frontend does the same for
/// instant feedback; this is the real gate, since anyone can call the API directly.
/// </summary>
public static class QuerySanitizer
{
    public const int MaxLength = 200;

    /// <summary>The cleaned query (possibly empty). Does not truncate: see <see cref="IsTooLong"/>.</summary>
    public static string Clean(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return "";
        }

        var builder = new StringBuilder(raw.Length);
        var pendingSpace = false;
        foreach (var c in raw)
        {
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            // Control characters (\0, ESC…) and invisible format characters (zero-width space, bidi overrides).
            if (char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)
            {
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    public static bool IsTooLong(string cleaned) => cleaned.Length > MaxLength;
}
