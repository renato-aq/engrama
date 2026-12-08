using Engrama.Core.Search;
using Xunit;

namespace Engrama.Core.Tests.Search;

public class TextFoldingTests
{
    [Theory]
    [InlineData("Rotação de Certificados", "rotacao de certificados")]
    [InlineData("ÉÀÜÑç", "eaunc")]
    [InlineData("Straße", "straße")]
    [InlineData("🔐 key", "🔐 key")]
    public void Ignores_case_and_accents_and_keeps_the_length(string text, string expected)
    {
        Assert.Equal(expected, TextFolding.Fold(text));
        Assert.Equal(text.Length, TextFolding.Fold(text).Length);
    }
}
