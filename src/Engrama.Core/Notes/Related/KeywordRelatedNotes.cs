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
/// are left out of the query. Terms shorter than four letters match only whole words.</item>
/// <item>A note is related when it contains at least two terms of the query, at least one of them in its title or
/// tags; or when it shares one term with the note in the title or tags of both, and that term is rare in the
/// base: in the title or tags of at most three notes or a tenth of them, whichever is more. A rare word, such as
/// "mTLS" in an English and a Portuguese note, is the strongest sign a keyword method has.</item>
/// <item>Order: more terms, then a higher score, then the same project, then the path.</item>
/// </list>
/// </summary>
public sealed class KeywordRelatedNotes : IRelatedNotes
{
    public const int MinimumTerms = 2;
    public const int WholeWordsBelow = 4;
    public const int RareInAtMost = 3;
    public const double RareInAtMostShare = 0.1;

    // Folded, as the terms are: without accents and in lowercase.
    private static readonly FrozenSet<string> _commonWords = new[]
    {
        "an", "and", "are", "as", "at", "be", "by", "for", "from", "how", "in", "into", "is", "it", "its", "of",
        "on", "or", "the", "to", "with", "without", "what", "when", "where", "why", "this", "that", "these",
        "those", "vs", "via", "your", "my", "our", "we", "you", "not", "no", "about", "after", "before", "new",
        "use", "uses", "using", "used", "can", "do", "does", "all", "any", "get", "set", "up", "out",
        "os", "um", "uma", "uns", "umas", "de", "do", "da", "dos", "das", "em", "na", "nos", "nas",
        "por", "para", "pra", "com", "sem", "ou", "que", "se", "ao", "aos", "como", "mais", "menos", "entre",
        "sobre", "ate", "apos", "seu", "sua", "seus", "suas", "meu", "minha", "nosso", "nossa", "este", "esta",
        "estes", "estas", "esse", "essa", "isso", "isto", "nao", "sim", "novo", "nova",
        "usar", "uso", "usa", "usando", "usado", "pelo", "pela", "num", "numa", "ser", "sao", "tem", "qual",
        "quando", "onde", "porque", "tambem", "ja",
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

        var others = notes.Where(note => note.Path != query.Path).ToList();
        var titlesAndTags = others.ToDictionary(note => note.Path, TitleAndTags);
        var rareTerms = RareTerms(terms, [.. titlesAndTags.Values]);
        var required = Math.Min(MinimumTerms, terms.Count);

        IReadOnlyList<RelatedNote> related =
        [
            .. others
                .Where(note => !query.Excluded.Contains(note.Path))
                .Select(note => (Note: note, Match: Keywords.Match(note, terms, note.Body, WholeWordsBelow)))
                .Where(item => item.Match is { } match
                    && ((match.MatchedTerms >= required && match.TitleOrTagTerms > 0)
                        || rareTerms.Any(term => Keywords.ContainsWord(titlesAndTags[item.Note.Path], term, term.Length < WholeWordsBelow))))
                .OrderByDescending(item => item.Match!.MatchedTerms)
                .ThenByDescending(item => item.Match!.Score)
                .ThenByDescending(item => item.Note.Note?.Metadata.Project == query.Project)
                .ThenBy(item => item.Note.Path.Value, StringComparer.Ordinal)
                .Take(limit)
                .Select(item => new RelatedNote(item.Note.Path, item.Note.Title)),
        ];

        return Task.FromResult(related);
    }

    // The query terms are the note's own title and tags, so a rare term is in the title or tags of both notes
    // once the candidate has it there. Counted over the other notes of the base, from the scan in memory.
    private static List<string> RareTerms(List<string> terms, List<string> titlesAndTags)
    {
        var limit = Math.Max(RareInAtMost, RareInAtMostShare * titlesAndTags.Count);

        return
        [
            .. terms.Where(term => titlesAndTags.Count(text => Keywords.ContainsWord(text, term, term.Length < WholeWordsBelow)) <= limit),
        ];
    }

    private static string TitleAndTags(ScannedNote note) =>
        TextFolding.Fold($"{note.Title} {string.Join(' ', note.Note?.Metadata.Tags ?? [])}");
}
