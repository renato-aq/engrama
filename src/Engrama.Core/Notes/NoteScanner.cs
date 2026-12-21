namespace Engrama.Core.Notes;

/// <summary>
/// A note as found in the repository. <see cref="Note"/> is null when its front matter is not valid, which
/// happens with notes written by hand.
/// </summary>
public sealed record ScannedNote(StoredNote Stored, Note? Note)
{
    public NotePath Path => Stored.Path;

    public string Title => Note?.Metadata.Title ?? System.IO.Path.GetFileNameWithoutExtension(Path.Value);

    /// <summary>
    /// The body, where links are read. Without valid front matter, the text after the front matter when the
    /// note has one, so that a link inside invalid front matter does not count; otherwise the whole text.
    /// </summary>
    public string Body =>
        Note?.Body ?? (NoteMarkdown.BodyOffset(Stored.Content) is >= 0 and var offset ? Stored.Content[offset..] : Stored.Content);
}

/// <summary>
/// Reads every note in the repository. Until the index exists, listing and searching read the files
/// (ADR-004).
/// </summary>
public static class NoteScanner
{
    public static async Task<IReadOnlyList<ScannedNote>> ScanAsync(INoteRepository notes, CancellationToken cancellationToken)
    {
        var scanned = new List<ScannedNote>();

        foreach (var path in await notes.ListAsync(cancellationToken))
        {
            // A note deleted after it was listed is skipped.
            if ((await notes.ReadAsync(path, cancellationToken)).TryGetValue(out var stored, out _))
            {
                var note = NoteMarkdown.Parse(stored.Content).TryGetValue(out var parsed, out _) ? parsed : null;
                scanned.Add(new ScannedNote(stored, note));
            }
        }

        return scanned;
    }
}
