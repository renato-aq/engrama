using System.Collections.Frozen;
using Engrama.Core.Search;

namespace Engrama.Core.Notes.Related;

/// <summary>
/// Related notes by keyword, with the matching of search (ADR-008, related notes).
/// <list type="bullet">
/// <item>The query is the title and the tags of the note. The body is left out: its headings are mostly the
/// sections of the template, shared by every note of a type, and its words would make long notes look related
/// to everything.</item>
/// <item>Common words of English and Portuguese, and terms made only of digits, such as spec numbers and dates,
/// are left out of the query.</item>
/// <item>A note is related when it contains at least two terms of the query, or the one term of a query of one
/// word, and at least one of them is in its title or tags. A word shared in the body only is not enough.</item>
/// <item>Order: more terms, then a higher score, then the same project, then the path.</item>
/// </list>
/// </summary>
public sealed class KeywordRelatedNotes : IRelatedNotes
{
    public const int MinimumTerms = 2;

    // Folded, as the terms are: without accents and in lowercase.
    private static readonly FrozenSet<string> _commonWords = new[]
    {
        "an", "and", "are", "as", "at", "be", "by", "for", "from", "how", "in", "into", "is", "it", "its", "of",
        "on", "or", "the", "to", "with", "without", "what", "when", "where", "why", "this", "that", "these",
        "those", "vs", "via", "your", "my", "our", "we", "you", "not", "no", "about", "after", "before", "new",
        "os", "as", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "em", "no", "na", "nos", "nas",
        "por", "para", "pra", "com", "sem", "ou", "que", "se", "ao", "aos", "como", "mais", "menos", "entre",
        "sobre", "ate", "apos", "seu", "sua", "seus", "suas", "meu", "minha", "nosso", "nossa", "este", "esta",
        "estes", "estas", "esse", "essa", "isso", "isto", "nao", "sim", "novo", "nova",
    }.ToFrozenSet(StringComparer.Ordinal);

    public Task<IReadOnlyList<RelatedNote>> FindAsync(
        RelatedNotesQuery query, IReadOnlyList<ScannedNote> notes, int limit, CancellationToken cancellationToken)
    {
        var terms = Keywords.Terms($"{query.Title} {string.Join(' ', query.Tags)}")
            .Where(term => !_commonWords.Contains(term) && !term.All(char.IsDigit))
            .ToList();

        if (terms.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<RelatedNote>>([]);
        }

        var required = Math.Min(MinimumTerms, terms.Count);

        IReadOnlyList<RelatedNote> related =
        [
            .. notes
                .Where(note => note.Path != query.Path && !query.Excluded.Contains(note.Path))
                .Select(note => (Note: note, Match: Keywords.Match(note, terms, note.Body)))
                .Where(item => item.Match is { } match && match.MatchedTerms >= required && match.TitleOrTagTerms > 0)
                .OrderByDescending(item => item.Match!.MatchedTerms)
                .ThenByDescending(item => item.Match!.Score)
                .ThenByDescending(item => item.Note.Note?.Metadata.Project == query.Project)
                .ThenBy(item => item.Note.Path.Value, StringComparer.Ordinal)
                .Take(limit)
                .Select(item => new RelatedNote(item.Note.Path, item.Note.Title)),
        ];

        return Task.FromResult(related);
    }
}
