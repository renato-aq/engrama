using System.Globalization;
using System.Text;

namespace Engrama.Core.Notes;

/// <summary>
/// Names of files and project folders: lowercase ASCII letters, digits and hyphens (ADR-005).
/// </summary>
public static class Slug
{
    public const int MaxLength = 80;

    /// <summary>
    /// Returns an empty string when the text has no Latin letters or digits.
    /// </summary>
    public static string From(string text)
    {
        var slug = new StringBuilder(MaxLength);
        var pendingHyphen = false;

        // Decomposition separates a letter from its accent, which is then dropped.
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                var needed = pendingHyphen ? 2 : 1;
                if (slug.Length + needed > MaxLength)
                {
                    break;
                }

                if (pendingHyphen)
                {
                    slug.Append('-');
                    pendingHyphen = false;
                }

                slug.Append(char.ToLowerInvariant(character));
            }
            else if (char.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                pendingHyphen = slug.Length > 0;
            }
        }

        return slug.ToString();
    }

    public static bool IsValid(string text) => text.Length > 0 && From(text) == text;
}
