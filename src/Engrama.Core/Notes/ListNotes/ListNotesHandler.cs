namespace Engrama.Core.Notes.ListNotes;

/// <param name="Kind">Only the notes of the projects of this kind, their overviews included (ADR-010).</param>
public sealed record ListNotesQuery(
    string? Folder, string? Type, string? Tag, string? Project, int? Limit, string? Plan = null, string? Kind = null);

public sealed record NoteList(IReadOnlyList<ScannedNote> Notes, int Total);

/// <summary>
/// Lists notes in path order. Filters on type, tag and project use the front matter, which is
/// authoritative (ADR-005), so notes without valid front matter only match a folder. The plan filter
/// returns the plan and its specs (ADR-007): a spec by its <c>plan</c> field, and a plan note, which has no
/// such field, by the folder that holds it (<see cref="NoteLayout.PlanOf"/>). The kind filter returns the notes
/// of the projects of a kind, read from their overviews in the same scan: a note without a project, or of a
/// project without a readable overview, matches no kind (ADR-010).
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

        ProjectKind? kind = null;
        if (!string.IsNullOrWhiteSpace(query.Kind))
        {
            if (ProjectKinds.TryParse(query.Kind.Trim(), out var parsedKind))
            {
                kind = parsedKind;
            }
            else
            {
                problems.Add($"`kind` has an unknown value. Use one of: {ProjectKinds.Allowed}.");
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

        var scanned = await NoteScanner.ScanAsync(notes, cancellationToken);
        var projectKinds = kind is null ? null : KindsOfProjects(scanned);

        var matches = scanned
            .Where(note => string.IsNullOrEmpty(folder) || note.Path.Value.StartsWith(folder + "/", StringComparison.Ordinal))
            .Where(note => type is null || note.Note?.Metadata.Type == type)
            .Where(note => tag is null || (note.Note?.Metadata.Tags.Contains(tag) ?? false))
            .Where(note => project is null || note.Note?.Metadata.Project == project)
            .Where(note => plan is null || (note.Note is { } parsed && NoteLayout.PlanOf(note.Path, parsed.Metadata) == plan))
            .Where(note => projectKinds is null
                || (ProjectOf(note) is { } noteProject && projectKinds.TryGetValue(noteProject, out var projectKind) && projectKind == kind))
            .ToList();

        return new NoteList([.. matches.Take(limit)], matches.Count);
    }

    // The kind of each project, from its overview: a valid note of type project that belongs to it (ADR-010,
    // rule 12). An overview without the field is a software project. When a project has several overviews,
    // `projects/<project>/overview.md` counts, the one Engrama writes; without it, the first in path order.
    private static Dictionary<string, ProjectKind> KindsOfProjects(IReadOnlyList<ScannedNote> scanned)
    {
        var kinds = new Dictionary<string, ProjectKind>(StringComparer.Ordinal);
        foreach (var note in scanned)
        {
            if (note.Note?.Metadata is { Type: NoteType.Project } metadata && ProjectOf(note) is { } project)
            {
                if (note.Path.Value == $"{NoteLayout.ProjectsFolder}/{project}/{NoteLayout.OverviewFile}")
                {
                    kinds[project] = metadata.ProjectKind;
                }
                else
                {
                    kinds.TryAdd(project, metadata.ProjectKind);
                }
            }
        }

        return kinds;
    }

    // The project of a note, by its `project` field. An overview written by hand without the field belongs to the
    // project whose folder holds it; any other note without the field belongs to no project.
    private static string? ProjectOf(ScannedNote note) =>
        note.Note?.Metadata switch
        {
            { Project: { } project } => project,
            { Type: NoteType.Project } => NoteLayout.ProjectOf(note.Path),
            _ => null,
        };
}
