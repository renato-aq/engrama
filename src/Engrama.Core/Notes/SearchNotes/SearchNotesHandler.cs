using System.Text.RegularExpressions;
using Engrama.Core.Search;

namespace Engrama.Core.Notes.SearchNotes;

public sealed record SearchNotesQuery(string? Query, string? Type, string? Tag, string? Project, int? Limit, string? Plan = null);

/// <param name="MatchedTerms">How many distinct terms of the query the note contains.</param>
public sealed record SearchHit(ScannedNote Note, int MatchedTerms, int Score, string Snippet);

public sealed record SearchResults(IReadOnlyList<SearchHit> Hits, int Total, int Terms);

/// <summary>
/// Keyword search over the files of the repository (ADR-004), until the index of Phase 2 exists. Notes that
/// contain more terms of the query come first, so a question in natural language still finds them; the
/// title and tags weigh more than the body. Terms match the start of words.
/// </summary>
public sealed partial class SearchNotesHandler(INoteRepository notes)
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;
    public const int MaxTerms = 20;
    public const int SnippetLength = 200;

    private const int TitleWeight = 10;
    private const int TagWeight = 6;
    private const int PathWeight = 3;
    private const int MaxBodyOccurrences = 5;

    public async Task<Result<SearchResults>> HandleAsync(SearchNotesQuery query, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        var terms = Terms(query.Query);

        if (terms.Count == 0)
        {
            problems.Add("`query` is required: words to look for, with at least two letters or digits each.");
        }
        else if (terms.Count > MaxTerms)
        {
            problems.Add($"`query` has {terms.Count} words. The maximum is {MaxTerms}. Keep the most specific ones.");
        }

        NoteType? type = null;
        if (!string.IsNullOrWhiteSpace(query.Type))
        {
            if (NoteTypes.TryParse(query.Type.Trim(), out var parsed))
            {
                type = parsed;
            }
            else
            {
                problems.Add($"`type` has an unknown value. Use one of: {string.Join(", ", NoteTypes.Names.Select(name => $"`{name}`"))}.");
            }
        }

        var limit = query.Limit ?? DefaultLimit;
        if (limit is < 1 or > MaxLimit)
        {
            problems.Add($"`limit` must be between 1 and {MaxLimit}.");
        }

        if (problems.Count > 0)
        {
            return Failure.Invalid(problems);
        }

        var tag = string.IsNullOrWhiteSpace(query.Tag) ? null : NoteMetadata.NormalizeTag(query.Tag);
        var project = string.IsNullOrWhiteSpace(query.Project) ? null : query.Project.Trim();
        var plan = string.IsNullOrWhiteSpace(query.Plan) ? null : query.Plan.Trim();

        var hits = (await NoteScanner.ScanAsync(notes, cancellationToken))
            .Where(note => type is null || note.Note?.Metadata.Type == type)
            .Where(note => tag is null || (note.Note?.Metadata.Tags.Contains(tag) ?? false))
            .Where(note => project is null || note.Note?.Metadata.Project == project)
            .Where(note => plan is null || (note.Note is { } parsed && NoteLayout.PlanOf(note.Path, parsed.Metadata) == plan))
            .Select(note => Match(note, terms))
            .OfType<SearchHit>()
            .OrderByDescending(hit => hit.MatchedTerms)
            .ThenByDescending(hit => hit.Score)
            .ThenBy(hit => hit.Note.Path.Value, StringComparer.Ordinal)
            .ToList();

        return new SearchResults([.. hits.Take(limit)], hits.Count, terms.Count);
    }

    private static List<string> Terms(string? query) =>
        [.. WordPattern().Matches(TextFolding.Fold(query ?? ""))
            .Select(match => match.Value)
            .Where(term => term.Length >= 2)
            .Distinct(StringComparer.Ordinal)];

    private static SearchHit? Match(ScannedNote note, List<string> terms)
    {
        var title = TextFolding.Fold(note.Title);
        var tags = TextFolding.Fold(string.Join(' ', note.Note?.Metadata.Tags ?? []));
        var path = TextFolding.Fold(note.Path.Value);
        var body = note.Note?.Body ?? note.Stored.Content;
        var foldedBody = TextFolding.Fold(body);

        var matched = 0;
        var score = 0;
        var firstPosition = -1;

        foreach (var term in terms)
        {
            var termScore = 0;
            if (IndexOfWord(title, term, 0) >= 0)
            {
                termScore += TitleWeight;
            }

            if (IndexOfWord(tags, term, 0) >= 0)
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
            }
        }

        return matched == 0 ? null : new SearchHit(note, matched, score, Snippet(body, firstPosition));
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

    // Around the first match in the body, or the start of the body when only the title or tags matched.
    private static string Snippet(string body, int position)
    {
        var start = Math.Max(0, position < 0 ? 0 : position - (SnippetLength / 3));
        var length = Math.Min(SnippetLength, body.Length - start);
        var snippet = WhitespacePattern().Replace(body.Substring(start, length), " ").Trim();

        return (start > 0 ? "…" : "") + snippet + (start + length < body.Length ? "…" : "");
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
