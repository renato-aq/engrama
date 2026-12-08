using System.Text;

namespace Engrama.Core.Notes;

/// <summary>
/// The validated front matter of a note.
/// </summary>
public sealed class NoteMetadata
{
    public const int MaxTitleLength = 200;

    private NoteMetadata(string title, NoteType type, IReadOnlyList<string> tags, string? project, DateOnly created)
    {
        Title = title;
        Type = type;
        Tags = tags;
        Project = project;
        Created = created;
    }

    public string Title { get; }

    public NoteType Type { get; }

    /// <summary>
    /// Lowercase, without spaces or repetitions, so that filters do not depend on how a tag was typed.
    /// </summary>
    public IReadOnlyList<string> Tags { get; }

    /// <summary>
    /// The folder name of the project, or null for general knowledge.
    /// </summary>
    public string? Project { get; }

    public DateOnly Created { get; }

    public static Result<NoteMetadata> Create(
        string? title,
        string? type,
        IEnumerable<string>? tags,
        string? project,
        DateOnly created)
    {
        var problems = new List<string>();
        var metadata = Validate(title, type, tags, project, created, problems);

        return problems.Count > 0 ? Failure.Invalid(problems) : metadata;
    }

    /// <summary>
    /// Adds what is wrong to <paramref name="problems"/>. The returned metadata is only meaningful when
    /// nothing was added.
    /// </summary>
    internal static NoteMetadata Validate(
        string? title,
        string? type,
        IEnumerable<string>? tags,
        string? project,
        DateOnly created,
        List<string> problems)
    {
        return new NoteMetadata(
            ValidateTitle(title, problems),
            ValidateType(type, problems),
            ValidateTags(tags, problems),
            ValidateProject(project, problems),
            created);
    }

    private static string ValidateTitle(string? title, List<string> problems)
    {
        title = title?.Trim() ?? "";

        if (title.Length == 0)
        {
            problems.Add("`title` is required.");
        }
        else if (title.Length > MaxTitleLength)
        {
            problems.Add($"`title` has {title.Length} characters. The maximum is {MaxTitleLength}.");
        }

        if (HasLineBreakOrControl(title))
        {
            problems.Add("`title` must be a single line without control characters.");
        }

        return title;
    }

    private static NoteType ValidateType(string? type, List<string> problems)
    {
        type = type?.Trim() ?? "";

        if (!NoteTypes.TryParse(type, out var parsed))
        {
            var allowed = string.Join(", ", NoteTypes.Names.Select(name => $"`{name}`"));
            problems.Add(type.Length == 0
                ? $"`type` is required. Use one of: {allowed}."
                : $"`type` has an unknown value. Use one of: {allowed}.");
        }

        return parsed;
    }

    private static List<string> ValidateTags(IEnumerable<string>? tags, List<string> problems)
    {
        var normalized = (tags ?? []).Select(NormalizeTag).Distinct(StringComparer.Ordinal).ToList();

        if (normalized.Any(tag => tag.Length == 0 || HasLineBreakOrControl(tag)))
        {
            problems.Add("`tags` must not contain empty tags or control characters.");
        }

        return normalized;
    }

    private static string? ValidateProject(string? project, List<string> problems)
    {
        project = project?.Trim();

        if (string.IsNullOrEmpty(project))
        {
            return null;
        }

        if (!Slug.IsValid(project))
        {
            var suggestion = Slug.From(project);
            problems.Add(
                "`project` must be the folder name of the project: lowercase letters, digits and hyphens"
                + (suggestion.Length > 0 ? $", such as `{suggestion}`." : "."));
        }

        return project;
    }

    /// <summary>
    /// Lowercase, with words joined by hyphens and without a leading <c>#</c>.
    /// </summary>
    public static string NormalizeTag(string tag)
    {
        var words = tag.Trim().TrimStart('#').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        return string.Join('-', words).Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    // U+2028 and U+2029 are line breaks in YAML, but not control characters in .NET.
    private static bool HasLineBreakOrControl(string text) =>
        text.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029');
}
