using FindThatBook.Core.Text;

namespace FindThatBook.Core.Matching;

/// <summary>Someone credited on a work who is not a primary author, with their role when the catalog gives one.</summary>
public sealed record Contributor(string Name, string? Role);

/// <summary>Turns catalog role labels into the words explanations use: "Adaptation" → "adaptor".</summary>
public static class ContributorRoles
{
    public static string Normalize(string role)
    {
        var r = TextNormalizer.Normalize(role);
        return r switch
        {
            _ when r.Contains("adapt", StringComparison.Ordinal) => "adaptor",
            _ when r.Contains("illustr", StringComparison.Ordinal) => "illustrator",
            _ when r.Contains("transl", StringComparison.Ordinal) => "translator",
            _ when r.Contains("edit", StringComparison.Ordinal) => "editor",
            _ when r.Contains("introduc", StringComparison.Ordinal) || r.Contains("foreword", StringComparison.Ordinal) => "introduction author",
            _ when r.Contains("narrat", StringComparison.Ordinal) => "narrator",
            _ => r,
        };
    }
}
