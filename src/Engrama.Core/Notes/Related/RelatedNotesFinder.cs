using Engrama.Core.Notes.Links;

namespace Engrama.Core.Notes.Related;

/// <param name="Notes">The related notes, empty when the search failed.</param>
/// <param name="Failure">Why the search failed, for the log; null when it did not.</param>
public sealed record RelatedNotesResult(IReadOnlyList<RelatedNote> Notes, Exception? Failure);

/// <summary>
/// Asks the similarity for the notes related to a note just written. It runs after the write, and a failure
/// gives no notes: it never undoes or hides a successful write. The failure is carried out, so that the driving
/// adapter, which has a logger, can log it. This departs from ADR-006, under which handlers do not catch
/// exceptions, because the write has already happened (ADR-008, related notes).
/// </summary>
public static class RelatedNotesFinder
{
    public const int MaxRelated = 5;

    /// <param name="body">The body as stored, links by path, so that the notes it links to are left out.</param>
    /// <param name="scanned">The notes of the write's single scan.</param>
    public static async Task<RelatedNotesResult> FindAsync(
        IRelatedNotes related,
        NotePath path,
        NoteMetadata metadata,
        string body,
        IReadOnlyList<ScannedNote> scanned,
        CancellationToken cancellationToken)
    {
        try
        {
            var linked = WikiLink.Extract(body)
                .Where(link => !link.IsInNote)
                .Select(link => link.TargetPath)
                .OfType<NotePath>()
                .ToHashSet();

            var notes = await related.FindAsync(
                new RelatedNotesQuery(path, metadata.Title, metadata.Tags, metadata.Project, body, linked),
                scanned,
                MaxRelated,
                cancellationToken);

            return new RelatedNotesResult(notes, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // The note is already written: the suggestions are optional (spec 005).
        catch (Exception exception)
#pragma warning restore CA1031
        {
            return new RelatedNotesResult([], exception);
        }
    }
}
