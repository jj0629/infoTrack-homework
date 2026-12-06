using FindThatBook.Core.Domain;
using FindThatBook.Core.Text;

namespace FindThatBook.Core.Matching;

/// <summary>A candidate work after duplicate merging and author resolution, with precomputed comparison keys.</summary>
public sealed record ResolvedWork(
    CatalogWork Work,
    IReadOnlyList<CatalogAuthor> PrimaryAuthors,
    IReadOnlyList<Contributor> Contributors,
    WorkVariant Variant,
    int MergedDuplicateRecords)
{
    /// <summary>Whole title, comparable (see <see cref="TextNormalizer.TitleKey"/>).</summary>
    public string TitleKey { get; } = TextNormalizer.TitleKey(Work.Title);

    /// <summary>Main title only, comparable (see <see cref="TextNormalizer.MainTitleKey"/>).</summary>
    public string MainTitleKey { get; } = TextNormalizer.MainTitleKey(Work.Title);

    /// <summary>Significant words of the whole title, in order: "A Tale of Two Cities" → tale, two, cities.</summary>
    public IReadOnlyList<string> TitleSignificantWords { get; } = TextNormalizer.SignificantTokens(TextNormalizer.TitleKey(Work.Title));

    /// <summary>Significant words of the main title, in order.</summary>
    public IReadOnlyList<string> MainTitleSignificantWords { get; } = TextNormalizer.SignificantTokens(TextNormalizer.MainTitleKey(Work.Title));

    /// <summary>Every word of the title and subtitle, including parenthesised parts ("Novels (… / Hobbit)").</summary>
    public IReadOnlyList<string> TitleWords { get; } = TextNormalizer.Tokens($"{TextNormalizer.TitleKey(Work.Title)} {Work.Subtitle}");
}

/// <summary>
/// Prepares raw catalog works for matching. Open Library has two data problems this handles:
/// <list type="number">
/// <item>Duplicate records: the same book catalogued more than once ("Pride and Prejudice" twice,
/// a Dixon-only fragment of the Hobbit graphic novel).</item>
/// <item>No author roles: a work lists adaptors and illustrators as equal authors (the Hobbit graphic
/// novel lists Dixon, Deming, Tolkien, with Dixon first).</item>
/// </list>
/// </summary>
public static class WorkResolver
{
    /// <param name="works">Candidates from every search, possibly with repeats.</param>
    /// <param name="editionContributors">Roles from edition records, by work key (only fetched for some works).</param>
    public static IReadOnlyList<ResolvedWork> Resolve(
        IEnumerable<CatalogWork> works,
        IReadOnlyDictionary<string, IReadOnlyList<EditionContributor>>? editionContributors = null)
    {
        var unique = works.DistinctBy(w => w.WorkKey).ToList();
        var (kept, mergedCounts) = MergeDuplicateRecords(unique);
        var canonicalAuthors = CanonicalAuthorsByMainTitle(kept);

        return [.. kept.Select(work =>
        {
            var canonical = canonicalAuthors[TextNormalizer.MainTitleKey(work.Title)];
            var (primary, others) = SplitAuthors(work, canonical);
            var roles = editionContributors?.GetValueOrDefault(work.WorkKey) ?? [];
            return new ResolvedWork(
                work,
                primary,
                BuildContributors(primary, others, roles),
                WorkVariants.Detect(work.Title, work.Subtitle, work.Authors.Select(a => a.Name)),
                mergedCounts.GetValueOrDefault(work.WorkKey));
        })];
    }

    /// <summary>
    /// A work is a duplicate record of another when it has the same title key, fewer editions, and
    /// every one of its authors is also on the other work (by key or by name). Duplicates are dropped; the kept work
    /// borrows a missing year or cover from them. A work with extra authors (an adaptation listing its
    /// adaptor) is NOT a duplicate of the original, so the Hobbit graphic novel stays a separate result.
    /// </summary>
    private static (List<CatalogWork> Kept, Dictionary<string, int> MergedCounts) MergeDuplicateRecords(List<CatalogWork> works)
    {
        var kept = new List<CatalogWork>();
        var merged = new Dictionary<string, int>();

        foreach (var group in works.GroupBy(w => TextNormalizer.TitleKey(w.Title)))
        {
            var survivors = new List<CatalogWork>();
            foreach (var work in group.OrderByDescending(w => w.EditionCount).ThenBy(w => w.WorkKey, StringComparer.Ordinal))
            {
                var index = survivors.FindIndex(s => work.Authors.All(a => s.Authors.Any(b => SameAuthor(a, b))));
                if (index < 0)
                {
                    survivors.Add(work);
                    continue;
                }

                var survivor = survivors[index];
                survivors[index] = survivor with
                {
                    FirstPublishYear = survivor.FirstPublishYear ?? work.FirstPublishYear,
                    CoverId = survivor.CoverId ?? work.CoverId,
                };
                merged[survivor.WorkKey] = merged.GetValueOrDefault(survivor.WorkKey) + 1;
            }

            kept.AddRange(survivors);
        }

        return (kept, merged);
    }

    /// <summary>For each main title, the authors of its canonical work: the one with the most editions.</summary>
    private static Dictionary<string, IReadOnlyList<CatalogAuthor>> CanonicalAuthorsByMainTitle(List<CatalogWork> works) =>
        works.GroupBy(w => TextNormalizer.MainTitleKey(w.Title))
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(w => w.EditionCount).ThenBy(w => w.WorkKey, StringComparer.Ordinal).First().Authors);

    /// <summary>
    /// Authors also on the title's canonical work are primary; the rest are contributors. If a work
    /// shares no author with the canonical work, it's a different book with the same title, and all
    /// its authors are primary.
    /// </summary>
    private static (List<CatalogAuthor> Primary, List<CatalogAuthor> Others) SplitAuthors(CatalogWork work, IReadOnlyList<CatalogAuthor> canonical)
    {
        bool OnCanonical(CatalogAuthor author) => canonical.Any(c => SameAuthor(author, c));

        var shared = work.Authors.Where(OnCanonical).ToList();
        return shared.Count == 0
            ? ([.. work.Authors], [])
            : (shared, [.. work.Authors.Where(a => !OnCanonical(a))]);
    }

    /// <summary>
    /// Contributors are the work's non-primary authors, with roles from edition records where the names
    /// match, plus anyone else the editions credit (e.g. an illustrator not listed on the work).
    /// </summary>
    private static List<Contributor> BuildContributors(
        List<CatalogAuthor> primary, List<CatalogAuthor> others, IReadOnlyList<EditionContributor> roles)
    {
        string? RoleOf(string name) => roles.FirstOrDefault(r => SamePerson(r.Name, name)) is { } r
            ? ContributorRoles.Normalize(r.Role)
            : null;

        var contributors = others.Select(a => new Contributor(a.Name, RoleOf(a.Name))).ToList();
        foreach (var role in roles)
        {
            var alreadyListed = contributors.Any(c => SamePerson(c.Name, role.Name)) || primary.Any(p => SamePerson(p.Name, role.Name));
            if (!alreadyListed)
            {
                contributors.Add(new Contributor(role.Name, ContributorRoles.Normalize(role.Role)));
            }
        }

        return contributors;
    }

    /// <summary>
    /// Same author: same key, or the same name. Open Library sometimes has two author records for one
    /// person (one "A Tale Of Two Cities" is under a second "Charles Dickens" record).
    /// </summary>
    public static bool SameAuthor(CatalogAuthor a, CatalogAuthor b) => a.Key == b.Key || SamePerson(a.Name, b.Name);

    /// <summary>Same normalized name words, in any order ("Wenzel, David" = "David Wenzel").</summary>
    public static bool SamePerson(string a, string b) =>
        TextNormalizer.Tokens(a).ToHashSet().SetEquals(TextNormalizer.Tokens(b));
}
