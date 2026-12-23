using DeviceTransfers.Application;
using DeviceTransfers.Persistence;

namespace DeviceTransfers.Tests;

public class SearchTests
{
    [Theory]
    [InlineData("Mühasibatlıq", "muhasibatliq")]
    [InlineData("İT şöbəsi", "it sobesi")]
    [InlineData("ÇAĞRI MƏRKƏZİ", "cagri merkezi")]
    [InlineData("IŞIQ", "isiq")]
    [InlineData("Gəncə ofisi", "gence ofisi")]
    public void Azerbaijani_letters_are_folded_to_plain_ones(string text, string folded)
    {
        Assert.Equal(folded, SearchHelper.NormalizeForSearch(text));
    }

    [Fact]
    public void Other_text_is_only_lower_cased()
    {
        Assert.Equal("latitude 5440 принтер", SearchHelper.NormalizeForSearch("Latitude 5440 Принтер"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_text_folds_to_nothing(string text)
    {
        Assert.Equal(string.Empty, SearchHelper.NormalizeForSearch(text));
    }

    [Fact]
    public void A_pattern_looks_for_the_folded_word_anywhere_in_the_text()
    {
        Assert.Equal("%sobe%", SearchSql.Contains(" Şöbə "));
    }

    [Fact]
    public void Wildcards_in_the_word_are_taken_as_typed()
    {
        Assert.Equal(@"%100\%\_a\\b%", SearchSql.Contains(@"100%_a\b"));
    }
}
