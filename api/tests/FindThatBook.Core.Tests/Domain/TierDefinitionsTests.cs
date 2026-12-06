using FindThatBook.Core.Domain;

namespace FindThatBook.Core.Tests.Domain;

public sealed class TierDefinitionsTests
{
    [Fact]
    public void Every_tier_is_described_once_in_order() =>
        Assert.Equal(Enum.GetValues<MatchTier>(), TierDefinitions.All.Select(d => d.Tier));

    [Fact]
    public void Every_description_has_text_and_an_example() =>
        Assert.All(TierDefinitions.All, d =>
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Label));
            Assert.False(string.IsNullOrWhiteSpace(d.Description));
            Assert.False(string.IsNullOrWhiteSpace(d.ExampleQuery));
            Assert.False(string.IsNullOrWhiteSpace(d.ExampleOutcome));
        });
}
