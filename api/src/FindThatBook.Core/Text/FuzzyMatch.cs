namespace FindThatBook.Core.Text;

/// <summary>Word comparison that forgives one-letter typos in longer words.</summary>
public static class FuzzyMatch
{
    /// <summary>Words shorter than this must match exactly: "cat" vs "car" are different words.</summary>
    public const int MinLengthForTypos = 5;

    /// <summary>
    /// True if two normalized words are equal, or both are at least <see cref="MinLengthForTypos"/>
    /// letters and differ by one edit (an insertion, deletion, substitution or swap of neighbours).
    /// "huckelberry" ≈ "huckleberry", "dicken" ≈ "dickens".
    /// </summary>
    public static bool WordsMatch(string a, string b)
    {
        if (a == b)
        {
            return true;
        }

        return a.Length >= MinLengthForTypos && b.Length >= MinLengthForTypos
            && Math.Abs(a.Length - b.Length) <= 1
            && EditDistance(a, b) <= 1;
    }

    /// <summary>True if <paramref name="word"/> matches any of <paramref name="words"/>.</summary>
    public static bool ContainsWord(IEnumerable<string> words, string word) => words.Any(w => WordsMatch(w, word));

    /// <summary>
    /// Optimal string alignment distance: Levenshtein distance that also counts swapping two
    /// neighbouring letters as one edit. Words here are short, so the full table is cheap.
    /// </summary>
    public static int EditDistance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++)
        {
            d[i, 0] = i;
        }

        for (var j = 0; j <= b.Length; j++)
        {
            d[0, j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                {
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
        }

        return d[a.Length, b.Length];
    }
}
