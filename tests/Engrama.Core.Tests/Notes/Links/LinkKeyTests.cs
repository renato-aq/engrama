using Engrama.Core.Notes.Links;
using Xunit;

namespace Engrama.Core.Tests.Notes.Links;

// ADR-008, rule 6.
public class LinkKeyTests
{
    [Theory]
    [InlineData("Restoring a PostgreSQL backup", "restoring a postgresql backup")]
    [InlineData("restoring a postgresql backup!", "restoring a postgresql backup")]
    [InlineData("  Rotação   de certificados ", "rotacao de certificados")]
    [InlineData("A | B", "a b")]
    [InlineData("C# tips", "c tips")]
    [InlineData("API 日本", "api 日本")]
    public void Ignores_case_accents_and_punctuation(string title, string key)
    {
        Assert.Equal(key, LinkKey.Of(title));
    }

    [Fact]
    public void Composed_and_decomposed_accents_give_the_same_key()
    {
        Assert.Equal(LinkKey.Of("Café"), LinkKey.Of("Cafe\u0301"));
    }

    [Fact]
    public void Is_not_truncated_like_a_slug()
    {
        var start = new string('a', 85);

        Assert.NotEqual(LinkKey.Of(start + " one"), LinkKey.Of(start + " two"));
    }

    [Theory]
    [InlineData("API 日本", "API 中国")]
    [InlineData("が", "か")]
    [InlineData("Сервер", "Server")]
    public void Keeps_the_letters_of_every_script(string one, string other)
    {
        Assert.NotEqual(LinkKey.Of(one), LinkKey.Of(other));
        Assert.NotEmpty(LinkKey.Of(one));
    }

    [Theory]
    [InlineData("!!!")]
    [InlineData("")]
    [InlineData(" - ")]
    public void Is_empty_without_letters_or_digits(string title)
    {
        Assert.Empty(LinkKey.Of(title));
    }
}
