namespace Engrama.Core.Notes.ListNotes;

public sealed record ListNotesQuery(string? Folder, string? Type, string? Tag, string? Project, int? Limit, string? Plan = null);

public sealed record NoteList(IReadOnlyList<ScannedNote> Notes, int Total);

/// <summary>
/// Lists notes in path order. Filters on type, tag and project use the front matter, which is
/// authoritative (ADR-005), so notes without valid front matter only match a folder. The plan filter
/// returns the plan and its specs (ADR-007): a spec by its <c>plan</c> field, and a plan note, which has no
/// such field, by the folder that holds it (<see cref="NoteLayout.PlanOf"/>).
/// </summary>
public sealed class ListNotesHandler(INoteRepository notes)
{
    public const int DefaultLimit = 100;
    public const int MaxLimit = 500;

    public async Task<Result<NoteList>> HandleAsync(ListNotesQuery query, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        var folder = query.Folder?.Trim().Trim('/');
        var tag = string.IsNullOrWhiteSpace(query.Tag) ? null : NoteMetadata.NormalizeTag(query.Tag);
        var project = string.IsNullOrWhiteSpace(query.Project) ? null : query.Project.Trim();
        var plan = string.IsNullOrWhiteSpace(query.Plan) ? null : query.Plan.Trim();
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

        var matches = (await NoteScanner.ScanAsync(notes, cancellationToken))
            .Where(note => string.IsNullOrEmpty(folder) || note.Path.Value.StartsWith(folder + "/", StringComparison.Ordinal))
            .Where(note => type is null || note.Note?.Metadata.Type == type)
            .Where(note => tag is null || (note.Note?.Metadata.Tags.Contains(tag) ?? false))
            .Where(note => project is null || note.Note?.Metadata.Project == project)
            .Where(note => plan is null || (note.Note is { } parsed && NoteLayout.PlanOf(note.Path, parsed.Metadata) == plan))
            .ToList();

        return new NoteList([.. matches.Take(limit)], matches.Count);
    }
}
