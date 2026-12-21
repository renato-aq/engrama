using System.Text.RegularExpressions;
using Engrama.Core.Notes;

namespace Engrama.Core.Search;

/// <param name="MatchedTerms">How many distinct terms of the query the note contains.</param>
/// <param name="TitleOrTagTerms">How many of them are in the title or the tags.</param>
/// <param name="FirstBodyPosition">The first match in the folded body, or -1.</param>
public sealed record KeywordMatch(int MatchedTerms, int Score, int TitleOrTagTerms, int FirstBodyPosition);

/// <summary>
/// Keyword matching over the text of a note, shared by search and related notes (ADR-004): terms match the
/// start of words, ignoring case and accents, and the title and tags weigh more than the body.
/// </summary>
public static partial class Keywords
{
    private const int TitleWeight = 10;
    private const int TagWeight = 6;
    private const int PathWeight = 3;
    private const int MaxBodyOccurrences = 5;

    /// <summary>
    /// The distinct words of the text, folded, with at least two letters or digits each.
    /// </summary>
    public static List<string> Terms(string? text) =>
        [.. WordPattern().Matches(TextFolding.Fold(text ?? ""))
            .Select(match => match.Value)
            .Where(term => term.Length >= 2)
            .Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Null when the note contains no term.
    /// </summary>
    /// <param name="body">The text searched besides the title, tags and path.</param>
    public static KeywordMatch? Match(ScannedNote note, IReadOnlyList<string> terms, string body)
    {
        var title = TextFolding.Fold(note.Title);
        var tags = TextFolding.Fold(string.Join(' ', note.Note?.Metadata.Tags ?? []));
        var path = TextFolding.Fold(note.Path.Value);
        var foldedBody = TextFolding.Fold(body);

        var matched = 0;
        var score = 0;
        var titleOrTags = 0;
        var firstPosition = -1;

        foreach (var term in terms)
        {
            var termScore = 0;
            var inTitle = IndexOfWord(title, term, 0) >= 0;
            var inTags = IndexOfWord(tags, term, 0) >= 0;

            if (inTitle)
            {
                termScore += TitleWeight;
            }

            if (inTags)
            {
                termScore += TagWeight;
            }

            if (IndexOfWord(path, term, 0) >= 0)
            {
                termScore += PathWeight;
            }

            var position = IndexOfWord(foldedBody, term, 0);
            if (position >= 0)
            {
                termScore += Occurrences(foldedBody, term, position);
                if (firstPosition < 0 || position < firstPosition)
                {
                    firstPosition = position;
                }
            }

            if (termScore > 0)
            {
                matched++;
                score += termScore;
                titleOrTags += inTitle || inTags ? 1 : 0;
            }
        }

        return matched == 0 ? null : new KeywordMatch(matched, score, titleOrTags, firstPosition);
    }

    private static int Occurrences(string text, string term, int first)
    {
        var count = 0;
        for (var position = first; position >= 0 && count < MaxBodyOccurrences; position = IndexOfWord(text, term, position + term.Length))
        {
            count++;
        }

        return count;
    }

    // Terms match the start of words, so "cert" finds "cert-manager" but "new" does not find "renew".
    private static int IndexOfWord(string text, string term, int start)
    {
        for (var position = text.IndexOf(term, start, StringComparison.Ordinal);
            position >= 0;
            position = text.IndexOf(term, position + 1, StringComparison.Ordinal))
        {
            if (position == 0 || !char.IsLetterOrDigit(text[position - 1]))
            {
                return position;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();
}
