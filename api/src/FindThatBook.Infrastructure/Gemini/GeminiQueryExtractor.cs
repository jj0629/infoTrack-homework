using System.Globalization;
using FindThatBook.Core.Domain;
using FindThatBook.Core.Parsing;
using FindThatBook.Core.Ports;

namespace FindThatBook.Infrastructure.Gemini;

/// <summary>Query → hypotheses with Gemini, all queries in one call. Output is checked by <see cref="HypothesisGuard"/>.</summary>
public sealed class GeminiQueryExtractor(GeminiClient gemini) : IQueryExtractor
{
    public async Task<IReadOnlyList<IReadOnlyList<QueryHypothesis>>> ExtractAsync(IReadOnlyList<string> queries, CancellationToken cancellationToken)
    {
        if (queries.Count == 0)
        {
            return [];
        }

        var input = new ExtractInput([.. queries.Select((text, i) => new ExtractQuery(Id(i), text))]);
        var answer = await gemini.GenerateAsync<ExtractAnswer>("extract", GeminiPrompts.Extract, input, GeminiPrompts.ExtractSchema(), cancellationToken);

        var byId = (answer.Queries ?? []).Where(q => q.Id is not null).DistinctBy(q => q.Id).ToDictionary(q => q.Id!);
        if (queries.Select((_, i) => Id(i)).Any(id => !byId.ContainsKey(id)))
        {
            throw new AiUnavailableException("Gemini's answer was missing queries.");
        }

        return [.. queries.Select((text, i) => HypothesisGuard.Enforce(text, (byId[Id(i)].Hypotheses ?? []).Select(ToHypothesis).OfType<QueryHypothesis>()))];
    }

    private static string Id(int index) => "q" + (index + 1).ToString(CultureInfo.InvariantCulture);

    private static QueryHypothesis? ToHypothesis(ExtractHypothesis h)
    {
        HypothesisKind? kind = h.Kind switch
        {
            "literal" => HypothesisKind.Literal,
            "inferred" => HypothesisKind.Inferred,
            _ => null,
        };

        return kind is null
            ? null
            : new QueryHypothesis(Clean(h.Title), Clean(h.Author), h.Year, Words(h.EditionKeywords), Words(h.FreeTerms), kind.Value);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static IReadOnlyList<string> Words(IReadOnlyList<string>? words) =>
        [.. (words ?? []).Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w.Trim())];

    private sealed record ExtractInput(IReadOnlyList<ExtractQuery> Queries);

    private sealed record ExtractQuery(string Id, string Text);

    private sealed record ExtractAnswer(IReadOnlyList<ExtractAnswerQuery>? Queries);

    private sealed record ExtractAnswerQuery(string? Id, IReadOnlyList<ExtractHypothesis>? Hypotheses);

    private sealed record ExtractHypothesis(string? Kind, string? Title, string? Author, int? Year, IReadOnlyList<string>? EditionKeywords, IReadOnlyList<string>? FreeTerms);
}
