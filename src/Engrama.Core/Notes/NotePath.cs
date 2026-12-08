namespace Engrama.Core.Notes;

/// <summary>
/// The location of a note, relative to the root of the repository, with <c>/</c> as the separator
/// (ADR-005). It identifies the note in citations.
/// </summary>
public sealed record NotePath
{
    public const int MaxLength = 400;
    public const string Extension = ".md";

    private NotePath(string value)
    {
        Value = value;
    }

    public string Value { get; }

    public static Result<NotePath> Parse(string? path)
    {
        path ??= "";
        var problems = new List<string>();

        if (path.Length == 0)
        {
            problems.Add("The path is required.");
        }
        else if (path.Length > MaxLength)
        {
            problems.Add($"The path has {path.Length} characters. The maximum is {MaxLength}.");
        }

        if (path.StartsWith('/') || path.Contains('\\', StringComparison.Ordinal) || path.Contains(':', StringComparison.Ordinal))
        {
            problems.Add("The path must be relative to the root of the knowledge base and use `/` between folders.");
        }

        if (path.Any(char.IsControl))
        {
            problems.Add("The path must not contain control characters.");
        }

        var segments = path.TrimStart('/').Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment.StartsWith('.')))
        {
            problems.Add("The path must not contain empty segments, `.`, `..` or names that start with a dot.");
        }

        if (!path.EndsWith(Extension, StringComparison.Ordinal) || segments[^1] == Extension)
        {
            problems.Add($"The path must point to a `{Extension}` file, such as `runbooks/restoring-a-backup.md`.");
        }

        return problems.Count > 0 ? Failure.Invalid(problems) : new NotePath(path);
    }

    public override string ToString() => Value;
}
