namespace Engrama.Core.Notes.ReadNote;

/// <summary>
/// Reads a note from the repository, so that it can be read right after it is saved (ADR-004).
/// </summary>
public sealed class ReadNoteHandler(INoteRepository notes)
{
    public async Task<Result<StoredNote>> HandleAsync(string? path, CancellationToken cancellationToken)
    {
        if (!NotePath.Parse(path).TryGetValue(out var notePath, out var invalid))
        {
            return invalid;
        }

        var read = await notes.ReadAsync(notePath, cancellationToken);
        if (read.TryGetValue(out var note, out var failure))
        {
            return note;
        }

        return failure.Kind == FailureKind.NotFound
            ? new Failure(
                FailureKind.NotFound,
                $"There is no note at `{notePath}`. Paths are case-sensitive. Find the path with `list_notes` or `search_notes`.")
            : failure;
    }
}
