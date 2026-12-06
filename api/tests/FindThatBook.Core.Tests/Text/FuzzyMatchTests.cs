using FindThatBook.Core.Text;

namespace FindThatBook.Core.Tests.Text;

public sealed class FuzzyMatchTests
{
    [Theory]
    [InlineData("hobbit", "hobbit", true)]
    [InlineData("huckelberry", "huckleberry", true)]   // swapped neighbours
    [InlineData("dicken", "dickens", true)]            // missing letter
    [InlineData("tolkein", "tolkien", true)]           // the classic misspelling
    [InlineData("meyers", "meyer", true)]
    [InlineData("twilite", "twilight", false)]         // two edits
    [InlineData("cat", "car", false)]                  // short words must match exactly
    [InlineData("emma", "emmy", false)]
    public void Words_match_with_one_typo_in_longer_words(string a, string b, bool expected)
    {
        Assert.Equal(expected, FuzzyMatch.WordsMatch(a, b));
        Assert.Equal(expected, FuzzyMatch.WordsMatch(b, a));
    }

    [Theory]
    [InlineData("kitten", "sitting", 3)]
    [InlineData("ab", "ba", 1)]
    [InlineData("", "abc", 3)]
    public void Edit_distance(string a, string b, int expected) =>
        Assert.Equal(expected, FuzzyMatch.EditDistance(a, b));
}
