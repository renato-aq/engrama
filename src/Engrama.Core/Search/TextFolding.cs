using System.Globalization;
using System.Text;

namespace Engrama.Core.Search;

/// <summary>
/// Makes text comparable regardless of case and accents. Each character maps to exactly one character,
/// so positions in the folded text are positions in the original.
/// </summary>
public static class TextFolding
{
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);

        foreach (var character in text)
        {
            folded.Append(char.IsSurrogate(character) ? character : Base(character));
        }

        return folded.ToString();
    }

    private static char Base(char character)
    {
        if (char.IsAscii(character))
        {
            return char.ToLowerInvariant(character);
        }

        var decomposed = character.ToString().Normalize(NormalizationForm.FormD);
        var first = decomposed[0];

        return char.GetUnicodeCategory(first) == UnicodeCategory.NonSpacingMark
            ? char.ToLowerInvariant(character)
            : char.ToLowerInvariant(first);
    }
}
