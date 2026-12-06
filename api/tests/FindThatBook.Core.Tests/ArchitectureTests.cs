using System.Reflection;

namespace FindThatBook.Core.Tests;

/// <summary>Core must stay pure: no references to other solution projects or to ASP.NET.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void Core_does_not_reference_other_solution_projects_or_aspnet()
    {
        var references = Assembly.Load("FindThatBook.Core").GetReferencedAssemblies().Select(a => a.Name ?? "");

        Assert.DoesNotContain(references, name =>
            name.StartsWith("FindThatBook.", StringComparison.Ordinal) ||
            name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
