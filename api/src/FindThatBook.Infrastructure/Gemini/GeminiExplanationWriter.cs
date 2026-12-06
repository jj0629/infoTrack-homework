using FindThatBook.Core.Domain;
using FindThatBook.Core.Matching;
using FindThatBook.Core.Ports;

namespace FindThatBook.Infrastructure.Gemini;

/// <summary>
/// Match facts → one-sentence explanations with Gemini, all candidates in one call. Each sentence is
/// checked; anything unusable is left out so Core uses its template for that candidate instead.
/// </summary>
public sealed class GeminiExplanationWriter(GeminiClient gemini) : IExplanationWriter
{
    public const int MaxWords = 40;      // the prompt asks for 30; a little slack before rejecting
    public const int MaxCharacters = 300;

    public async Task<ExplanationResult> ExplainAsync(IReadOnlyList<ExplanationRequest> candidates, bool rerank, CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
        {
            return new ExplanationResult(new Dictionary<string, string>(), null);
        }

        var input = new ExplainInput([.. candidates.Select(ToInput)]);
        var instructions = rerank ? GeminiPrompts.Explain + GeminiPrompts.Rerank : GeminiPrompts.Explain;
        var answer = await gemini.GenerateAsync<ExplainAnswer>("explain", instructions, input, GeminiPrompts.ExplainSchema(rerank), cancellationToken);

        var sent = candidates.Select(c => c.Id).ToHashSet();
        var explanations = (answer.Explanations ?? [])
            .Where(e => e.Id is not null && sent.Contains(e.Id) && IsAcceptable(e.Text))
            .DistinctBy(e => e.Id)
            .ToDictionary(e => e.Id!, e => e.Text!.Trim());

        IReadOnlyList<string>? order = rerank
            ? [.. (answer.PreferredOrder ?? []).Where(sent.Contains).Distinct()]
            : null;

        return new ExplanationResult(explanations, order);
    }

    /// <summary>One short plain sentence: no line breaks, no markdown, no links, not too long.</summary>
    public static bool IsAcceptable(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= MaxCharacters
            && trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= MaxWords
            && !trimmed.Contains('\n', StringComparison.Ordinal)
            && !trimmed.Contains("http", StringComparison.OrdinalIgnoreCase)
            && !trimmed.Contains("**", StringComparison.Ordinal)
            && !trimmed.StartsWith('-');
    }

    /// <summary>Only the facts, named the way the prompt refers to them.</summary>
    private static ExplainCandidate ToInput(ExplanationRequest request)
    {
        var f = request.Facts;
        return new ExplainCandidate(
            request.Id,
            request.Query,
            request.Title,
            (int)f.Tier,
            TierDefinitions.All.First(d => d.Tier == f.Tier).Label,
            f.TitleMatch.ToString().ToLowerInvariant(),
            f.AuthorMatch.ToString().ToLowerInvariant(),
            f.MatchedPerson,
            f.MatchedPersonRole,
            f.PrimaryAuthors,
            [.. f.Contributors.Select(c => new ExplainContributor(c.Name, c.Role))],
            f.FirstPublishYear,
            f.YearMatched,
            f.HypothesisKind == HypothesisKind.Inferred,
            f.Variant.ToString().ToLowerInvariant(),
            f.EditionCount,
            f.UnmatchedTerms);
    }

    private sealed record ExplainInput(IReadOnlyList<ExplainCandidate> Candidates);

    private sealed record ExplainCandidate(
        string Id,
        string Query,
        string Title,
        int Tier,
        string TierLabel,
        string TitleMatch,
        string AuthorMatch,
        string? MatchedPerson,
        string? MatchedPersonRole,
        IReadOnlyList<string> PrimaryAuthors,
        IReadOnlyList<ExplainContributor> Contributors,
        int? FirstPublishYear,
        bool YearMatched,
        bool Inferred,
        string Variant,
        int EditionCount,
        IReadOnlyList<string> UnmatchedTerms);

    private sealed record ExplainContributor(string Name, string? Role);

    private sealed record ExplainAnswer(IReadOnlyList<ExplainAnswerItem>? Explanations, IReadOnlyList<string>? PreferredOrder);

    private sealed record ExplainAnswerItem(string? Id, string? Text);
}
