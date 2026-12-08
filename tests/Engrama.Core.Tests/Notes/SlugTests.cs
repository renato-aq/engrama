using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class SlugTests
{
    [Theory]
    [InlineData("Restoring a PostgreSQL backup", "restoring-a-postgresql-backup")]
    [InlineData("Rotação de certificados: ação nº 1", "rotacao-de-certificados-acao-n-1")]
    [InlineData("  C# & .NET -- tips!  ", "c-net-tips")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("日本語", "")]
    [InlineData("", "")]
    public void Keeps_only_lowercase_ascii_letters_digits_and_hyphens(string text, string expected)
    {
        Assert.Equal(expected, Slug.From(text));
    }

    [Fact]
    public void Is_limited_in_length_without_ending_in_a_hyphen()
    {
        Assert.Equal(new string('a', 80), Slug.From(new string('a', 200)));
        Assert.Equal(new string('a', 79), Slug.From(new string('a', 79) + " b"));
    }

    [Theory]
    [InlineData("payments-gateway", true)]
    [InlineData("Payments Gateway", false)]
    [InlineData("payments--gateway", false)]
    [InlineData("-payments", false)]
    [InlineData("..", false)]
    [InlineData("", false)]
    public void Recognizes_valid_slugs(string text, bool expected)
    {
        Assert.Equal(expected, Slug.IsValid(text));
    }
}
