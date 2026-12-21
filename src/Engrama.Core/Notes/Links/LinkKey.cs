using System.Globalization;
using System.Text;

namespace Engrama.Core.Notes.Links;

/// <summary>
/// The key that titles are compared by (ADR-008, rule 6): case, accents and punctuation do not matter. Unlike
/// <see cref="Slug"/>, it is not truncated and it keeps the letters of every script.
/// </summary>
public static class LinkKey
{
    /// <summary>
    /// Words in lowercase, separated by one space. Empty when the text has no letters or digits.
    /// </summary>
    public static string Of(string text)
    {
        var key = new StringBuilder(text.Length);
        var pendingSeparator = false;

        foreach (var rune in text.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            // Only the combining diacritics of Latin, Greek and Cyrillic are accents. Marks of other scripts,
            // such as the Japanese voicing marks, change the letter, so they are kept.
            if (rune.Value is >= 0x0300 and <= 0x036F)
            {
                continue;
            }

            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsLetterOrDigit(rune) || category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                if (pendingSeparator && key.Length > 0)
                {
                    key.Append(' ');
                }

                pendingSeparator = false;
                key.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else
            {
                pendingSeparator = true;
            }
        }

        return key.ToString().Normalize(NormalizationForm.FormC);
    }
}
