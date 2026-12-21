namespace Engrama.Core.Notes.Links;

/// <summary>
/// A note that links to another one.
/// </summary>
/// <param name="Title">The title of the front matter or, without valid front matter, the file name.</param>
public sealed record Backlink(NotePath Path, string Title);

/// <summary>
/// The notes that link to a note (ADR-008). Only links by path count: it is a comparison of paths, and no title
/// is resolved, so links still written by title, which <c>save_note</c> reports as waiting, do not count.
/// </summary>
public static class Backlinks
{
    /// <summary>
    /// In path order, each note once. The note itself does not count, nor do links that the extraction skips,
    /// such as links inside code and embeds of attachments. A heading after the path still counts, and so does
    /// an embed of the note.
    /// </summary>
    public static IReadOnlyList<Backlink> To(NotePath target, IEnumerable<ScannedNote> scanned) =>
    [
        .. scanned
            .Where(note => note.Path != target)
            .Where(note => WikiLink.Extract(note.Note?.Body ?? note.Stored.Content)
                .Any(link => !link.IsInNote && link.TargetPath == target))
            .OrderBy(note => note.Path.Value, StringComparer.Ordinal)
            .Select(note => new Backlink(note.Path, note.Title)),
    ];
}
