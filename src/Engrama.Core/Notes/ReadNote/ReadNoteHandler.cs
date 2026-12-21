using Engrama.Core.Notes.Links;

namespace Engrama.Core.Notes.ReadNote;

/// <param name="Note">The note as it is in the repository. Its revision is the one of this content alone.</param>
/// <param name="Backlinks">The first <see cref="ReadNoteHandler.MaxBacklinks"/> notes that link to it.</param>
/// <param name="TotalBacklinks">How many notes link to it in all.</param>
public sealed record ReadNoteResult(StoredNote Note, IReadOnlyList<Backlink> Backlinks, int TotalBacklinks);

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

        var scanned = await NoteScanner.ScanAsync(notes, cancellationToken);

        // The scan skips what it cannot read, so the repository says why.
        var note = scanned.FirstOrDefault(scannedNote => scannedNote.Path == notePath)?.Stored;
        if (note is null)
        {
            var read = await notes.ReadAsync(notePath, cancellationToken);
            if (!read.TryGetValue(out note, out var failure))
            {
                return failure.Kind == FailureKind.NotFound
                    ? new Failure(
                        FailureKind.NotFound,
                        $"There is no note at `{notePath}`. Paths are case-sensitive. Find the path with `list_notes` or `search_notes`.")
                    : failure;
            }
        }

        var backlinks = Backlinks.To(notePath, scanned);
        return new ReadNoteResult(note, [.. backlinks.Take(MaxBacklinks)], backlinks.Count);
    }
}
