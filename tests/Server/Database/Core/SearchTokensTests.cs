using DevInstance.DevCoreApp.Shared.Utils.Core;
using Xunit;

namespace DevInstance.DevCoreApp.Tests.Server.Database.Core;

/// <summary>
/// A search is split into words and every word must match some field. Pins the tokenizer
/// every query <c>Search()</c>, the highlighter and the client-side filters share.
/// </summary>
public class SearchTokensTests
{
    [Fact]
    public void splits_on_whitespace_and_lower_cases()
    {
        Assert.Equal(new[] { "yuriy", "frankiv" }, SearchTokens.Split("  Yuriy \t Frankiv "));
    }

    [Fact]
    public void drops_duplicates_and_punctuation_separators()
    {
        Assert.Equal(new[] { "acme", "corp" }, SearchTokens.Split("Acme, corp; ACME"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void blank_search_has_no_tokens(string? search)
    {
        Assert.Empty(SearchTokens.Split(search));
    }

    [Fact]
    public void caps_the_number_of_tokens()
    {
        Assert.Equal(SearchTokens.MaxTokens, SearchTokens.Split("a b c d e f g h i j").Length);
    }

    [Fact]
    public void keeps_phone_punctuation_inside_a_word()
    {
        Assert.Equal(new[] { "(555)", "123-4567" }, SearchTokens.Split("(555) 123-4567"));
    }

    [Theory]
    [InlineData("Yuriy Frankiv", true)]
    [InlineData("frankiv yuriy", true)]   // order does not matter
    [InlineData("Yuriy Acme", true)]      // words may match different fields
    [InlineData("Yuriy Globex", false)]   // every word must match somewhere
    [InlineData("", true)]                // no search matches everything
    public void matches_requires_every_word_in_some_field(string search, bool expected)
    {
        Assert.Equal(expected, SearchTokens.Matches(search, "Yuriy Frankiv", null, "Acme Corp"));
    }
}
