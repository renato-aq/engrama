using Engrama.Core.Notes.Links;

namespace Engrama.Core.Notes.ReadNote;

/// <param name="Note">The note as it is in the repository. Its revision is the one of this content alone.</param>
/// <param name="Backlinks">The first <see cref="ReadNoteHandler.MaxBacklinks"/> notes that link to it.</param>
/// <param name="TotalBacklinks">How many notes link to it in all.</param>
/// <param name="BacklinksListed">False when another note could not be read, so the backlinks are unknown.</param>
public sealed record ReadNoteResult(StoredNote Note, IReadOnlyList<Backlink> Backlinks, int TotalBacklinks, bool BacklinksListed = true);

/// <summary>
/// Reads a note from the repository, so that it can be read right after it is saved (ADR-004), with the notes
/// that link to it (ADR-008). The repository is read once.
/// </summary>
public sealed class ReadNoteHandler(INoteRepository notes)
{
    public const int MaxBacklinks = 50;

    public async Task<Result<ReadNoteResult>> HandleAsync(string? path, CancellationToken cancellationToken)
    {
        if (!NotePath.Parse(path).TryGetValue(out var notePath, out var invalid))
        {
            return invalid;
        }

        // A note that cannot be read elsewhere in the base must not stop the user from reading this one, which
        // is all that read_note needed before backlinks. Only the backlinks are given up, and the result says so.
        IReadOnlyList<ScannedNote>? scanned;
        try
        {
            scanned = await NoteScanner.ScanAsync(notes, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            scanned = null;
        }

        var found = scanned?.FirstOrDefault(note => note.Path == notePath);
        if (found is null)
        {
            // The scan skips what it cannot read, so the repository says why.
            var read = await notes.ReadAsync(notePath, cancellationToken);
            if (!read.TryGetValue(out var stored, out var failure))
            {
                return failure.Kind == FailureKind.NotFound
                    ? new Failure(
                        FailureKind.NotFound,
                        $"There is no note at `{notePath}`. Paths are case-sensitive. Find the path with `list_notes` or `search_notes`.")
                    : failure;
            }

            // On a file system that ignores case, a path spelled in another case reads the note. The answer is
            // for its real path, so that the backlinks are right and the assistant goes on with that path.
            found = scanned?.FirstOrDefault(note => string.Equals(note.Path.Value, notePath.Value, StringComparison.OrdinalIgnoreCase))
                ?? new ScannedNote(stored, null);
        }

        if (scanned is null)
        {
            return new ReadNoteResult(found.Stored, [], 0, BacklinksListed: false);
        }

        var backlinks = Backlinks.To(found.Path, scanned);
        return new ReadNoteResult(found.Stored, [.. backlinks.Take(MaxBacklinks)], backlinks.Count);
    }
}
