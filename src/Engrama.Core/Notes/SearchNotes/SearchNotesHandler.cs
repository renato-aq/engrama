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

    public async Task<Result<SearchResults>> HandleAsync(SearchNotesQuery query, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        var terms = Keywords.Terms(query.Query);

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

    private static SearchHit? Match(ScannedNote note, List<string> terms)
    {
        var body = note.Note?.Body ?? note.Stored.Content;

        return Keywords.Match(note, terms, body) is { } match
            ? new SearchHit(note, match.MatchedTerms, match.Score, Snippet(body, match.FirstBodyPosition))
            : null;
    }

    // Around the first match in the body, or the start of the body when only the title or tags matched.
    private static string Snippet(string body, int position)
    {
        var start = Math.Max(0, position < 0 ? 0 : position - (SnippetLength / 3));
        var length = Math.Min(SnippetLength, body.Length - start);
        var snippet = WhitespacePattern().Replace(body.Substring(start, length), " ").Trim();

        return (start > 0 ? "…" : "") + snippet + (start + length < body.Length ? "…" : "");
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
