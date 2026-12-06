using System.Text.RegularExpressions;

namespace FindThatBook.Core.Matching;

/// <summary>Works that are not the book itself. They rank last within their tier and explanations say why.</summary>
public enum WorkVariant
{
    None,
    Collection,
    Adaptation,
    StudyGuide,
}

/// <summary>Recognises variants from catalog titles such as "[collection/set]" or "Novels (Emma / Persuasion)".</summary>
public static class WorkVariants
{
    private static readonly string[] StudyGuideMarkers = ["study guide", "sparknotes", "cliffsnotes", "cliffs notes", "summary of", "analysis of"];
    private static readonly string[] AdaptationMarkers = ["[adaptation", "graphic novel adaptation"];
    private static readonly string[] CollectionMarkers = ["box set", "boxed set", "omnibus", "complete works", "novels (", " / "];

    // Whole word only, so "Recollections" isn't a collection.
    private static readonly Regex CollectionWord = new(@"\bcollections?\b", RegexOptions.Compiled);

    // Study-guide publishers that Open Library lists as the author (a "A Tale of Two Cities" by "SparkNotes").
    private static readonly string[] StudyGuideAuthors = ["sparknotes", "cliffsnotes", "cliffs notes", "supersummary", "bookrags", "gradesaver"];

    public static WorkVariant Detect(string title, string? subtitle = null, IEnumerable<string>? authorNames = null)
    {
        var text = $"{title} {subtitle}".ToLowerInvariant();
        var authors = string.Join(' ', authorNames ?? []).ToLowerInvariant();
        if (StudyGuideMarkers.Any(text.Contains) || StudyGuideAuthors.Any(authors.Contains))
        {
            return WorkVariant.StudyGuide;
        }

        if (AdaptationMarkers.Any(text.Contains))
        {
            return WorkVariant.Adaptation;
        }

        return CollectionMarkers.Any(text.Contains) || CollectionWord.IsMatch(text) ? WorkVariant.Collection : WorkVariant.None;
    }
}
