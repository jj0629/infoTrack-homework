using System.Text.RegularExpressions;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Ports;

namespace FindThatBook.Infrastructure.OpenLibrary;

/// <summary>Maps Open Library's JSON to Core's types, tolerating missing fields.</summary>
internal static partial class OpenLibraryMapper
{
    /// <summary>A search result as a candidate work. Null when it lacks a key or title (nothing to show).</summary>
    public static CatalogWork? ToCatalogWork(SearchDoc doc)
    {
        if (string.IsNullOrWhiteSpace(doc.Key) || string.IsNullOrWhiteSpace(doc.Title))
        {
            return null;
        }

        // author_key and author_name are parallel arrays.
        var keys = doc.AuthorKey ?? [];
        var names = doc.AuthorName ?? [];
        return new CatalogWork(
            StripPrefix(doc.Key, "/works/"),
            doc.Title.Trim(),
            string.IsNullOrWhiteSpace(doc.Subtitle) ? null : doc.Subtitle.Trim(),
            [.. keys.Zip(names, (key, name) => new CatalogAuthor(key, name))],
            doc.FirstPublishYear,
            doc.EditionCount ?? 0,
            doc.CoverI is > 0 ? doc.CoverI : null);
    }

    public static CatalogWorkDetails ToDetails(string workKey, WorkRecord work) => new(
        workKey,
        string.IsNullOrWhiteSpace(work.Subtitle) ? null : work.Subtitle.Trim(),
        YearIn(work.FirstPublishDate),
        work.Covers?.FirstOrDefault(c => c > 0) is > 0 and var cover ? cover : null);

    /// <summary>
    /// People credited on editions. Structured "contributors" entries when any edition has them;
    /// otherwise parsed from the free-text "by" statements.
    /// </summary>
    public static IReadOnlyList<EditionContributor> ToContributors(EditionsResponse editions)
    {
        var entries = editions.Entries ?? [];
        var structured = entries
            .SelectMany(e => e.Contributors ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Name) && !string.IsNullOrWhiteSpace(c.Role))
            .Select(c => new EditionContributor(c.Name!.Trim(), c.Role!.Trim()));

        var found = structured.Any()
            ? structured
            : entries.SelectMany(e => ByStatementParser.Parse(e.ByStatement));

        return [.. found.DistinctBy(c => (c.Name.ToLowerInvariant(), c.Role.ToLowerInvariant()))];
    }

    /// <summary>"January 1938" → 1938. The first plausible four-digit year, if any.</summary>
    public static int? YearIn(string? date) =>
        date is not null && YearPattern().Match(date) is { Success: true } match ? int.Parse(match.Value, System.Globalization.CultureInfo.InvariantCulture) : null;

    public static string StripPrefix(string value, string prefix) =>
        value.StartsWith(prefix, StringComparison.Ordinal) ? value[prefix.Length..] : value;

    [GeneratedRegex(@"\b(1[4-9]\d{2}|20\d{2})\b")]
    private static partial Regex YearPattern();
}

/// <summary>
/// Reads roles out of an edition's free-text "by" statement, e.g.
/// "J.R.R. Tolkien ; illustrated by David Wenzel ; adapted by Charles Dixon with Sean Deming".
/// English phrasing only; anything else yields nothing rather than a guess.
/// </summary>
internal static partial class ByStatementParser
{
    private static readonly Dictionary<string, string> Roles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["illustrated"] = "Illustrator",
        ["illustrations"] = "Illustrator",
        ["adapted"] = "Adaptation",
        ["edited"] = "Editor",
        ["translated"] = "Translator",
        ["introduction"] = "Introduction",
        ["foreword"] = "Introduction",
    };

    public static IEnumerable<EditionContributor> Parse(string? byStatement)
    {
        if (string.IsNullOrWhiteSpace(byStatement))
        {
            yield break;
        }

        foreach (var part in byStatement.Split(';'))
        {
            var match = RolePhrase().Match(part);
            if (!match.Success)
            {
                continue;
            }

            var role = Roles[match.Groups["verb"].Value];
            foreach (var name in NameSeparator().Split(match.Groups["names"].Value.Trim().TrimEnd('.')))
            {
                if (name.Trim().Length > 1)
                {
                    yield return new EditionContributor(name.Trim(), role);
                }
            }
        }
    }

    [GeneratedRegex(@"\b(?<verb>illustrated|illustrations|adapted|edited|translated|introduction|foreword)\s+by\s+(?<names>.+)", RegexOptions.IgnoreCase)]
    private static partial Regex RolePhrase();

    [GeneratedRegex(@"\s*(?:,|&|\bwith\b|\band\b)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex NameSeparator();
}
