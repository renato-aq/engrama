namespace Engrama.Core.Notes.Related;

/// <summary>
/// The note just written, as the similarity sees it.
/// </summary>
/// <param name="Body">The body as stored. The keyword similarity does not read it; a semantic one would.</param>
/// <param name="Excluded">The notes it already links to, which are not suggested again.</param>
public sealed record RelatedNotesQuery(
    NotePath Path, string Title, IReadOnlyList<string> Tags, string? Project, string Body, IReadOnlySet<NotePath> Excluded);

public sealed record RelatedNote(NotePath Path, string Title);

/// <summary>
/// Finds the existing notes most like a note (ADR-008, related notes). A port: the keyword similarity is the
/// only implementation until Phase 2 brings a semantic one, which will read the index across the process
/// boundary (ADR-004). It is given the notes of the write's single scan.
/// <para>
/// It runs after the note is written, so the write waits for it. An adapter that crosses a process boundary must
/// enforce its own time limit and fail rather than hang: a failure only costs the suggestions. When the caller
/// cancels while it runs, the call ends as cancelled although the note is already stored.
/// </para>
/// </summary>
public interface IRelatedNotes
{
    /// <summary>
    /// At most <paramref name="limit"/>, most related first, never the note itself or an excluded note, and
    /// none when nothing is similar enough.
    /// </summary>
    Task<IReadOnlyList<RelatedNote>> FindAsync(
        RelatedNotesQuery query, IReadOnlyList<ScannedNote> notes, int limit, CancellationToken cancellationToken);
}
