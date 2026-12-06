using System.Reflection;

namespace FindThatBook.Infrastructure.Tests;

/// <summary>Dependencies point inwards: Infrastructure may use Core, never the API layer.</summary>
public sealed class ArchitectureTests
{
    [Fact]
    public void Infrastructure_does_not_reference_the_api_project()
    {
        var references = Assembly.Load("FindThatBook.Infrastructure").GetReferencedAssemblies().Select(a => a.Name ?? "");

        Assert.DoesNotContain("FindThatBook.Api", references);
    }
}
