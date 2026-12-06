using System.Text.Json;
using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Tests.Fixtures;

/// <summary>
/// Loads recorded Open Library responses into Core's types. A deliberately minimal mapping for
/// Core's tests; the production mapping lives in Infrastructure and has its own tests.
/// </summary>
public static class OpenLibraryFixtures
{
    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "fixtures", "openlibrary", name + ".json");

    /// <summary>Works from one or more recorded search.json responses, in order.</summary>
    public static IReadOnlyList<CatalogWork> Works(params string[] searchFixtures) =>
        [.. searchFixtures.SelectMany(LoadSearch)];

    private static IEnumerable<CatalogWork> LoadSearch(string name)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(PathOf(name)));
        foreach (var doc in json.RootElement.GetProperty("docs").EnumerateArray())
        {
            var keys = Strings(doc, "author_key");
            var names = Strings(doc, "author_name");
            yield return new CatalogWork(
                doc.GetProperty("key").GetString()!.Replace("/works/", "", StringComparison.Ordinal),
                doc.GetProperty("title").GetString()!,
                doc.TryGetProperty("subtitle", out var s) ? s.GetString() : null,
                [.. keys.Zip(names, (k, n) => new CatalogAuthor(k, n))],
                doc.TryGetProperty("first_publish_year", out var y) ? y.GetInt32() : null,
                doc.TryGetProperty("edition_count", out var e) ? e.GetInt32() : 0,
                doc.TryGetProperty("cover_i", out var c) ? c.GetInt64() : null);
        }
    }

    /// <summary>Contributor roles from a recorded editions.json response, keyed by work.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<EditionContributor>> Roles(string workKey)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(PathOf("editions_" + workKey)));
        IReadOnlyList<EditionContributor> roles =
        [
            .. json.RootElement.GetProperty("entries").EnumerateArray()
                .Where(e => e.TryGetProperty("contributors", out _))
                .SelectMany(e => e.GetProperty("contributors").EnumerateArray())
                .Select(c => new EditionContributor(c.GetProperty("name").GetString()!, c.GetProperty("role").GetString()!))
                .DistinctBy(c => (c.Name, c.Role)),
        ];
        return new Dictionary<string, IReadOnlyList<EditionContributor>> { [workKey] = roles };
    }

    private static IEnumerable<string> Strings(JsonElement doc, string property) =>
        doc.TryGetProperty(property, out var array) ? array.EnumerateArray().Select(x => x.GetString()!) : [];
}
