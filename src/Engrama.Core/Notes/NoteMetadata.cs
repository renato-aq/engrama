using System.Text;

namespace Engrama.Core.Notes;

/// <summary>
/// The validated front matter of a note.
/// </summary>
public sealed class NoteMetadata
{
    public const int MaxTitleLength = 200;

    private NoteMetadata(
        string title, NoteType type, IReadOnlyList<string> tags, string? project, string? plan, ProjectKind? kind, DateOnly created)
    {
        Title = title;
        Type = type;
        Tags = tags;
        Project = project;
        Plan = plan;
        Kind = kind;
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

    /// <summary>
    /// The folder name of the plan that a <see cref="NoteType.Spec"/> belongs to, in the same project. Null
    /// for every other type (ADR-007).
    /// </summary>
    public string? Plan { get; }

    /// <summary>
    /// The kind written in the overview of a project, or null when the field is absent, which means
    /// <see cref="ProjectKinds.Default"/>. Null for every other type (ADR-010).
    /// </summary>
    public ProjectKind? Kind { get; }

    /// <summary>
    /// The kind of the project this overview describes, the default when the field is absent.
    /// </summary>
    public ProjectKind ProjectKind => Kind ?? ProjectKinds.Default;

    public DateOnly Created { get; }

    public static Result<NoteMetadata> Create(
        string? title,
        string? type,
        IEnumerable<string>? tags,
        string? project,
        string? plan,
        DateOnly created,
        string? kind = null)
    {
        var problems = new List<string>();
        var metadata = Validate(title, type, tags, project, plan, kind, created, problems);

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
        string? plan,
        string? kind,
        DateOnly created,
        List<string> problems)
    {
        var validType = ValidateType(type, problems, out var parsedType);

        return new NoteMetadata(
            ValidateTitle(title, problems),
            parsedType,
            ValidateTags(tags, problems),
            ValidateProject(project, problems),
            ValidatePlan(plan, validType ? parsedType : null, problems),
            ValidateKind(kind, validType ? parsedType : null, problems),
            created);
    }

    // As for the plan, the type is null when it is not valid, and then only the value itself is checked.
    private static ProjectKind? ValidateKind(string? kind, NoteType? type, List<string> problems)
    {
        kind = kind?.Trim();

        if (string.IsNullOrEmpty(kind))
        {
            return null;
        }

        if (type is { } other && other != NoteType.Project)
        {
            problems.Add("`kind` is only for notes of type `project`, where it says what the project is. Omit `kind`.");
            return null;
        }

        if (!ProjectKinds.TryParse(kind, out var parsed))
        {
            problems.Add($"`kind` has an unknown value. Use one of: {ProjectKinds.Allowed}.");
            return null;
        }

        return parsed;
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

    private static bool ValidateType(string? type, List<string> problems, out NoteType parsed)
    {
        type = type?.Trim() ?? "";

        if (NoteTypes.TryParse(type, out parsed))
        {
            return true;
        }

        var allowed = string.Join(", ", NoteTypes.Names.Select(name => $"`{name}`"));
        problems.Add(type.Length == 0
            ? $"`type` is required. Use one of: {allowed}."
            : $"`type` has an unknown value. Use one of: {allowed}.");
        return false;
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

    // The type is null when it is not valid, and then only the value itself is checked.
    private static string? ValidatePlan(string? plan, NoteType? type, List<string> problems)
    {
        plan = plan?.Trim();

        if (string.IsNullOrEmpty(plan))
        {
            if (type == NoteType.Spec)
            {
                problems.Add(
                    "`plan` is required for a note of type `spec`: the folder name of the plan it belongs to. "
                    + "Save the plan first, as a note of type `plan`.");
            }

            return null;
        }

        // Asking to fix the value of a field that must be omitted would contradict the first message.
        if (type is { } other && other != NoteType.Spec)
        {
            problems.Add(other == NoteType.Plan
                ? "`plan` is only for notes of type `spec`. A plan is named after its title. Omit `plan`."
                : "`plan` is only for notes of type `spec`. Omit `plan`.");
        }
        else if (!Slug.IsValid(plan))
        {
            var suggestion = Slug.From(plan);
            problems.Add(
                "`plan` must be the folder name of the plan: lowercase letters, digits and hyphens"
                + (suggestion.Length > 0 ? $", such as `{suggestion}`." : "."));
        }

        return plan;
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
