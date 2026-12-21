namespace Engrama.Core.Notes;

/// <summary>
/// What a knowledge base gives a new note when the assistant does not say (ADR-010).
/// </summary>
/// <param name="ProjectKind">The kind of a new project, such as <see cref="Notes.ProjectKind.Goal"/> in a personal base.</param>
public sealed record NoteDefaults(ProjectKind ProjectKind)
{
    public static NoteDefaults Standard { get; } = new(ProjectKinds.Default);
}
