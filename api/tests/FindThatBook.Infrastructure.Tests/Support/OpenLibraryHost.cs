using FindThatBook.Core.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FindThatBook.Infrastructure.Tests.Support;

/// <summary>Builds the catalog exactly as the app registers it, but with a fake network underneath.</summary>
public static class OpenLibraryHost
{
    public static IBookCatalog Create(FakeHttpHandler network, double requestsPerSecond = 1000, string? contactEmail = "tester@example.com")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OpenLibrary:ContactEmail"] = contactEmail,
            ["OpenLibrary:RequestsPerSecond"] = requestsPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOpenLibraryCatalog(configuration).ConfigurePrimaryHttpMessageHandler(() => network);
        return services.BuildServiceProvider().GetRequiredService<IBookCatalog>();
    }
}
