using System.Collections.Frozen;

namespace Engrama.Core.Notes;

/// <summary>
/// What a project is, recorded in its overview (ADR-010). Who may see it is the base's job (ADR-009).
/// </summary>
public enum ProjectKind
{
    Software,
    Goal,
}

public static class ProjectKinds
{
    private static readonly FrozenDictionary<string, ProjectKind> _byName =
        Enum.GetValues<ProjectKind>().ToFrozenDictionary(NameOf, StringComparer.Ordinal);

    /// <summary>
    /// The names used in the front matter, in declaration order.
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = [.. Enum.GetValues<ProjectKind>().Select(NameOf)];

    /// <summary>
    /// The kind of an overview without the field, so that every project written before ADR-010 stays valid.
    /// </summary>
    public const ProjectKind Default = ProjectKind.Software;

    public static string NameOf(ProjectKind kind) => kind switch
    {
        ProjectKind.Software => "software",
        ProjectKind.Goal => "goal",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static bool TryParse(string name, out ProjectKind kind) => _byName.TryGetValue(name, out kind);

    /// <summary>
    /// The allowed values, for messages: <c>`software`, `goal`</c>.
    /// </summary>
    public static string Allowed => string.Join(", ", Names.Select(name => $"`{name}`"));
}
