namespace Engrama.Core.Notes;

/// <summary>
/// Where new notes go (ADR-005). The layout is a convention for writing: notes are valid anywhere.
/// </summary>
public static class NoteLayout
{
    public const string ProjectsFolder = "projects";
    public const string OverviewFile = "overview.md";
    public const string PlansFolder = "plans";
    public const string PlanFile = "plan.md";
    public const string SpecsFolder = "specs";

    public static string FolderOf(NoteType type) => type switch
    {
        NoteType.Adr => "adrs",
        NoteType.Runbook => "runbooks",
        NoteType.Incident => "incidents",
        NoteType.Snippet => "snippets",
        NoteType.Meeting => "meetings",
        NoteType.Study => "studies",
        NoteType.Reference => "references",
        NoteType.Note => "notes",
        NoteType.Project => ProjectsFolder,
        NoteType.Plan => PlansFolder,
        NoteType.Spec => SpecsFolder,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>
    /// The path of a new note. The slug of the title must not be empty. A plan is a folder named after its
    /// title, and its specs go inside it (ADR-007).
    /// </summary>
    /// <param name="project">
    /// The folder of the project that the metadata names, which may be inside a group (ADR-012, rule 8), or null
    /// when it names none.
    /// </param>
    public static NotePath PathFor(NoteMetadata metadata, ProjectFolder? project)
    {
        var slug = Slug.From(metadata.Title);
        var path = metadata.Type switch
        {
            NoteType.Project => $"{PrefixOf(project)}{OverviewFile}",
            NoteType.Plan => PlanPathFor(project, slug),
            NoteType.Spec => $"{PlanFolder(project, metadata.Plan!)}{SpecsFolder}/{slug}{NotePath.Extension}",
            _ => $"{PrefixOf(project)}{FolderOf(metadata.Type)}/{slug}{NotePath.Extension}",
        };

        return NotePath.Parse(path).TryGetValue(out var value, out var failure)
            ? value
            : throw new InvalidOperationException($"The layout produced an invalid path: {failure.Message}");
    }

    /// <summary>
    /// The path of the note of a plan, in a project or at the root when <paramref name="project"/> is null.
    /// The plan exists when this file exists.
    /// </summary>
    public static string PlanPathFor(ProjectFolder? project, string plan) => $"{PlanFolder(project, plan)}{PlanFile}";

    /// <summary>
    /// The plans of a project, or of the root when <paramref name="project"/> is null: the folders that hold
    /// a plan note.
    /// </summary>
    public static IEnumerable<string> PlansIn(IEnumerable<NotePath> paths, ProjectFolder? project)
    {
        var prefix = $"{PrefixOf(project)}{PlansFolder}/";

        return paths
            .Where(path => path.Value.StartsWith(prefix, StringComparison.Ordinal))
            .Select(path => path.Value[prefix.Length..].Split('/'))
            .Where(segments => segments is [_, PlanFile])
            .Select(segments => segments[0]);
    }

    /// <summary>
    /// The plan that a note belongs to, or null. A spec names its plan in the front matter, which is
    /// authoritative (ADR-005). A plan has no such field, so it is the folder that holds it, only when the
    /// note is at <c>plans/&lt;plan&gt;/plan.md</c> or <c>projects/&lt;project&gt;/plans/&lt;plan&gt;/plan.md</c>,
    /// the same places where <see cref="PlansIn"/> finds plans.
    /// </summary>
    public static string? PlanOf(NotePath path, NoteMetadata metadata) => metadata.Type switch
    {
        NoteType.Spec => metadata.Plan,
        NoteType.Plan => path.Value.Split('/') switch
        {
            [PlansFolder, var plan, PlanFile] => plan,
            [ProjectsFolder, _, PlansFolder, var plan, PlanFile] => plan,
            _ => null,
        },
        _ => null,
    };

    /// <summary>
    /// The project whose folder holds the note, or null for general knowledge.
    /// </summary>
    public static string? ProjectOf(NotePath path)
    {
        var segments = path.Value.Split('/');

        return segments.Length >= 3 && segments[0] == ProjectsFolder ? segments[1] : null;
    }

    private static string PrefixOf(ProjectFolder? project) => project is null ? "" : $"{project.Path}/";

    private static string PlanFolder(ProjectFolder? project, string plan) =>
        $"{PrefixOf(project)}{PlansFolder}/{plan}/";
}
