namespace Engrama.Core.Notes;

/// <summary>
/// The projects and groups that exist, read only from the paths of the notes (ADR-012, rules 4 and 5).
/// </summary>
public sealed class ProjectFolders
{
    // The wiki has no folder now, but bases in the old layout still have `wiki/` (ADR-013, rule 18).
    private static readonly HashSet<string> _reservedNames =
        [.. Enum.GetValues<NoteType>().Where(type => type != NoteType.Wiki).Select(NoteLayout.FolderOf), "wiki"];

    private readonly HashSet<string> _groups;

    private ProjectFolders(IEnumerable<ProjectFolder> projects)
    {
        // With the separator, folders sort in the same order as the paths of their notes.
        Projects = [.. projects.OrderBy(project => $"{project.Path}/", StringComparer.Ordinal)];
        _groups = [.. Projects.Select(project => project.Group).OfType<string>()];
        Groups = [.. _groups.Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Every project folder, in path order. A name appears more than once when its project is in several folders.
    /// </summary>
    public IReadOnlyList<ProjectFolder> Projects { get; }

    /// <summary>
    /// The names of the groups, in alphabetical order.
    /// </summary>
    public IReadOnlyList<string> Groups { get; }

    /// <summary>
    /// Expects the paths of all the notes: with only some of them, a group can look like a project.
    /// </summary>
    public static ProjectFolders From(IEnumerable<NotePath> paths) =>
        new(paths
            .Select(path => path.Value.Split('/'))
            .Where(segments => segments is [NoteLayout.ProjectsFolder, _, _, ..])
            .GroupBy(segments => segments[1], StringComparer.Ordinal)
            .SelectMany(folder => Classify(folder.Key, [.. folder])));

    /// <summary>
    /// Whether a new project or group is refused this name. An existing project directly in <c>projects/</c>
    /// may have it (ADR-012, rule 6).
    /// </summary>
    public static bool IsReserved(string name) => _reservedNames.Contains(name);

    /// <summary>
    /// The folders of a project, in path order: none when it does not exist, and more than one when files were
    /// moved or written by hand (ADR-012, rule 10).
    /// </summary>
    public IReadOnlyList<ProjectFolder> FoldersOf(string project) =>
        [.. Projects.Where(folder => folder.Name == project)];

    /// <summary>
    /// The project whose folder holds the note, or null when the note is in no existing project.
    /// </summary>
    public ProjectFolder? ProjectOf(NotePath path) =>
        Projects.FirstOrDefault(project => path.Value.StartsWith($"{project.Path}/", StringComparison.Ordinal));

    /// <summary>
    /// The group whose folder holds the note, or null. A note can be in a group and in none of its projects.
    /// </summary>
    public string? GroupOf(NotePath path) =>
        path.Value.Split('/') is [NoteLayout.ProjectsFolder, var folder, _, ..] && _groups.Contains(folder)
            ? folder
            : null;

    // The steps of ADR-012, rule 4, in order.
    private static List<ProjectFolder> Classify(string folder, IReadOnlyList<string[]> notes)
    {
        if (notes.Any(segments => segments is [_, _, var file] && NoteLayout.IsOverview(folder, file)))
        {
            return [new ProjectFolder(folder, Group: null)];
        }

        var grouped = notes
            .Where(segments => segments is [_, _, var name, var file] && NoteLayout.IsOverview(name, file) && !IsReserved(name))
            .Select(segments => new ProjectFolder(segments[2], Group: folder))
            // A folder with both names is still one project (ADR-014, rule 5).
            .Distinct()
            .ToList();

        return grouped.Count > 0 ? grouped : [new ProjectFolder(folder, Group: null)];
    }
}

/// <summary>
/// A folder that holds a project, inside a group or directly in <c>projects/</c> when <paramref name="Group"/>
/// is null.
/// </summary>
public sealed record ProjectFolder(string Name, string? Group)
{
    /// <summary>
    /// Relative to the root of the repository, without a <c>/</c> at the end.
    /// </summary>
    public string Path => Group is null
        ? $"{NoteLayout.ProjectsFolder}/{Name}"
        : $"{NoteLayout.ProjectsFolder}/{Group}/{Name}";

    /// <summary>
    /// Whether the note at <paramref name="path"/> is directly in this folder, with one of the names of its
    /// overview (<see cref="NoteLayout.IsOverview"/>).
    /// </summary>
    public bool HasOverviewAt(NotePath path) =>
        path.Value.StartsWith($"{Path}/", StringComparison.Ordinal)
        && NoteLayout.IsOverview(Name, path.Value[(Path.Length + 1)..]);
}
