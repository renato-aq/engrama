namespace Engrama.Core.Notes;

/// <summary>
/// Suggested sections for the body of each type of note. They guide the assistant and are not enforced.
/// </summary>
public static class NoteTemplates
{
    /// <summary>
    /// Returns null for <see cref="NoteType.Note"/>, which is free-form. A project overview has one template per
    /// kind (ADR-010); the kind is ignored for every other type.
    /// </summary>
    public static string? For(NoteType type, ProjectKind kind = ProjectKinds.Default)
    {
        if (type == NoteType.Note)
        {
            return null;
        }

        var suffix = type == NoteType.Project && kind != ProjectKinds.Default ? $"-{ProjectKinds.NameOf(kind)}" : "";
        var name = $"Templates/{NoteTypes.NameOf(type)}{suffix}.md";
        using var stream = typeof(NoteTemplates).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The template {name} is missing from the assembly.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    /// <summary>
    /// The headings of the template, or none for <see cref="NoteType.Note"/>.
    /// </summary>
    public static IReadOnlyList<string> SectionsOf(NoteType type, ProjectKind kind = ProjectKinds.Default) =>
        For(type, kind)?.Split('\n')
            .Where(line => line.StartsWith("## ", StringComparison.Ordinal))
            .Select(line => line[3..].Trim())
            .ToList() ?? [];
}
