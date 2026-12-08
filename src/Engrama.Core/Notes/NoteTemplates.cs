namespace Engrama.Core.Notes;

/// <summary>
/// Suggested sections for the body of each type of note. They guide the assistant and are not enforced.
/// </summary>
public static class NoteTemplates
{
    /// <summary>
    /// Returns null for <see cref="NoteType.Note"/>, which is free-form.
    /// </summary>
    public static string? For(NoteType type)
    {
        if (type == NoteType.Note)
        {
            return null;
        }

        var name = $"Templates/{NoteTypes.NameOf(type)}.md";
        using var stream = typeof(NoteTemplates).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The template {name} is missing from the assembly.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    /// <summary>
    /// The headings of the template, or none for <see cref="NoteType.Note"/>.
    /// </summary>
    public static IReadOnlyList<string> SectionsOf(NoteType type) =>
        For(type)?.Split('\n')
            .Where(line => line.StartsWith("## ", StringComparison.Ordinal))
            .Select(line => line[3..].Trim())
            .ToList() ?? [];
}
