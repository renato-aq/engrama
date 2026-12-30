namespace Engrama.Core.Notes;

/// <summary>
/// Where new notes go (ADR-005). The layout is a convention for writing: notes are valid anywhere.
/// </summary>
public static class NoteLayout
{
    public const string ProjectsFolder = "projects";
    /// <summary>
    /// The old name of an overview, still recognized but never created (ADR-014, rule 5). A new one is named by
    /// <see cref="OverviewFileOf"/>.
    /// </summary>
    public const string OverviewFile = "overview.md";
    public const string PlansFolder = "plans";
    public const string PlanFile = "plan.md";
    public const string SpecsFolder = "specs";
    /// <summary>
    /// The slug of the title that saves the main page of the wiki (ADR-013, rule 6).
    /// </summary>
    public const string WikiSlug = "wiki";

    /// <summary>
    /// The main page of the wiki, at the root, one per base (ADR-013, rule 1).
    /// </summary>
    public const string WikiFile = $"{WikiSlug}{NotePath.Extension}";

    /// <summary>
    /// The folder of the notes of a type. The type <see cref="NoteType.Wiki"/> has none, because the category of
    /// a page defines its folder (ADR-013, rule 3).
    /// </summary>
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
    /// title, and its specs go inside it (ADR-007). A wiki page is a folder named after its
    /// title, inside the folder of its only category, or the main page, with no category and the title "Wiki"
    /// (ADR-013, rules 5 and 6).
    /// </summary>
    /// <param name="project">
    /// The folder of the project that the metadata names, which may be inside a group (ADR-012, rule 8), or null
    /// when it names none. A note of type <see cref="NoteType.Project"/> always has one.
    /// </param>
    public static NotePath PathFor(NoteMetadata metadata, ProjectFolder? project)
    {
        var slug = Slug.From(metadata.Title);
        var path = metadata.Type switch
        {
            NoteType.Project => project is null
                ? throw new ArgumentNullException(nameof(project), "The overview of a project is named after its folder.")
                : $"{PrefixOf(project)}{OverviewFileOf(project.Name)}",
            NoteType.Plan => PlanPathFor(project, slug),
            NoteType.Spec => $"{PlanFolder(project, metadata.Plan!)}{SpecsFolder}/{slug}{NotePath.Extension}",
            NoteType.Wiki => WikiPathFor(metadata, slug),
            _ => $"{PrefixOf(project)}{FolderOf(metadata.Type)}/{slug}{NotePath.Extension}",
        };

        return NotePath.Parse(path).TryGetValue(out var value, out var failure)
            ? value
            : throw new InvalidOperationException($"The layout produced an invalid path: {failure.Message}");
    }

    /// <summary>
    /// The file name of a new overview, directly inside the folder named <paramref name="folder"/>
    /// (ADR-014, rule 1).
    /// </summary>
    public static string OverviewFileOf(string folder) => $"overview-{folder}{NotePath.Extension}";

    /// <summary>
    /// Whether <paramref name="file"/>, directly inside the folder named <paramref name="folder"/>, is the overview
    /// of that folder: <c>overview-&lt;folder&gt;.md</c>, or the old name, <c>overview.md</c>. Both are names, not
    /// paths, and the comparison is exact (ADR-014, rules 1, 5 and 6).
    /// </summary>
    public static bool IsOverview(string folder, string file) =>
        file == OverviewFileOf(folder) || file == OverviewFile;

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
    /// note is at <c>plans/&lt;plan&gt;/plan.md</c>, <c>projects/&lt;project&gt;/plans/&lt;plan&gt;/plan.md</c> or
    /// <c>projects/&lt;group&gt;/&lt;project&gt;/plans/&lt;plan&gt;/plan.md</c> (ADR-012, rule 16).
    /// </summary>
    public static string? PlanOf(NotePath path, NoteMetadata metadata) => metadata.Type switch
    {
        NoteType.Spec => metadata.Plan,
        NoteType.Plan => path.Value.Split('/') switch
        {
            [PlansFolder, var plan, PlanFile] => plan,
            [ProjectsFolder, _, PlansFolder, var plan, PlanFile] => plan,
            // A project in a group never has a reserved name (ADR-012, rule 4).
            [ProjectsFolder, _, var project, PlansFolder, var plan, PlanFile] when !ProjectFolders.IsReserved(project) => plan,
            _ => null,
        },
        _ => null,
    };

    private static string WikiPathFor(NoteMetadata metadata, string slug) => WikiCategories.In(metadata.Tags) switch
    {
        [var category] => $"{category.Folder}/{slug}/{OverviewFileOf(slug)}",
        [] when slug == WikiSlug => WikiFile,
        _ => throw new ArgumentException("A new wiki page has one category, or is the main page.", nameof(metadata)),
    };

    private static string PrefixOf(ProjectFolder? project) => project is null ? "" : $"{project.Path}/";

    private static string PlanFolder(ProjectFolder? project, string plan) =>
        $"{PrefixOf(project)}{PlansFolder}/{plan}/";
}
