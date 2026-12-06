using FindThatBook.Core.Text;

namespace FindThatBook.Core.Tests.Text;

public sealed class TextNormalizerTests
{
    [Theory]
    [InlineData("The Hobbit", "the hobbit")]
    [InlineData("  Pride   and\tPrejudice ", "pride and prejudice")]
    [InlineData("Brontë", "bronte")]                                 // accents stripped
    [InlineData("Gabriel García Márquez", "gabriel garcia marquez")]
    [InlineData("The Hobbit & The Lord of the Rings", "the hobbit and the lord of the rings")]
    [InlineData("J.R.R. Tolkien", "jrr tolkien")]                    // periods dropped
    [InlineData("J. R. R. Tolkien", "jrr tolkien")]                  // spaced initials joined
    [InlineData("Tolkien's", "tolkiens")]                            // apostrophes dropped
    [InlineData("Tolkien’s", "tolkiens")]                            // curly apostrophe too
    [InlineData("Harry Potter: Book 1!", "harry potter book 1")]     // other punctuation → space
    [InlineData("A Tale of Two Cities", "a tale of two cities")]     // a lone single letter is left alone
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Normalize(string? input, string expected) =>
        Assert.Equal(expected, TextNormalizer.Normalize(input));

    [Fact]
    public void Significant_tokens_drop_stopwords() =>
        Assert.Equal(["tale", "two", "cities"], TextNormalizer.SignificantTokens("A Tale of Two Cities"));

    [Theory]
    [InlineData("The Hobbit", "hobbit")]
    [InlineData("A Tale of Two Cities", "tale of two cities")]
    [InlineData("Tale of Two Cities", "tale of two cities")]                      // same key with or without the article
    [InlineData("A Tale of Two Cities [adaptation]", "tale of two cities")]       // bracketed notes ignored
    [InlineData("The Hobbit & The Lord of the Rings [collection/set]", "hobbit and the lord of the rings")]
    [InlineData("Theory of Everything", "theory of everything")]                   // "the" only as a whole word
    public void Title_key(string title, string expected) =>
        Assert.Equal(expected, TextNormalizer.TitleKey(title));

    [Theory]
    [InlineData("The Hobbit, or, There and Back Again", "hobbit")]
    [InlineData("The Hobbit, or There and Back Again", "hobbit")]
    [InlineData("Twilight: The Graphic Novel", "twilight")]
    [InlineData("Novels (Fellowship of the Ring / Hobbit)", "novels")]
    [InlineData("Adventures of Huckleberry Finn / Billy Budd / Red Badge of Courage", "adventures of huckleberry finn")]
    [InlineData("The Twilight Collection (Twilight)", "twilight collection")]
    [InlineData("A Tale of Two Cities [adaptation]", "tale of two cities")]
    public void Main_title_key_drops_subtitles_and_notes(string title, string expected) =>
        Assert.Equal(expected, TextNormalizer.MainTitleKey(title));
}
