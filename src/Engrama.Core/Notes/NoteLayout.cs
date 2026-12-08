namespace Engrama.Core.Notes;

/// <summary>
/// Where new notes go (ADR-005). The layout is a convention for writing: notes are valid anywhere.
/// </summary>
public static class NoteLayout
{
    public const string ProjectsFolder = "projects";
    public const string OverviewFile = "overview.md";

    public static string FolderOf(NoteType type) => type switch
    {
        NoteType.Adr => "adrs",
        NoteType.Runbook => "runbooks",
        NoteType.Incident => "incidents",
        NoteType.Snippet => "snippets",
        NoteType.Meeting => "meetings",
        NoteType.Study => "studies",
        NoteType.Note => "notes",
        NoteType.Project => ProjectsFolder,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>
    /// The path of a new note. The slug of the title must not be empty.
    /// </summary>
    public static NotePath PathFor(NoteMetadata metadata)
    {
        var path = metadata.Type == NoteType.Project
            ? $"{ProjectsFolder}/{metadata.Project}/{OverviewFile}"
            : $"{ProjectFolder(metadata.Project)}{FolderOf(metadata.Type)}/{Slug.From(metadata.Title)}{NotePath.Extension}";

        return NotePath.Parse(path).TryGetValue(out var value, out var failure)
            ? value
            : throw new InvalidOperationException($"The layout produced an invalid path: {failure.Message}");
    }

    /// <summary>
    /// The project whose folder holds the note, or null for general knowledge.
    /// </summary>
    public static string? ProjectOf(NotePath path)
    {
        var segments = path.Value.Split('/');

        return segments.Length >= 3 && segments[0] == ProjectsFolder ? segments[1] : null;
    }

    private static string ProjectFolder(string? project) =>
        project is null ? "" : $"{ProjectsFolder}/{project}/";
}
