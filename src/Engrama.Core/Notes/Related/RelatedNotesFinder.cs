using Engrama.Core.Notes.Links;

namespace Engrama.Core.Notes.Related;

/// <summary>
/// Asks the similarity for the notes related to a note just written. It runs after the write, and a failure
/// gives an empty list: it never undoes or hides a successful write.
/// </summary>
public static class RelatedNotesFinder
{
    public const int MaxRelated = 5;

    /// <param name="body">The body as stored, links by path, so that the notes it links to are left out.</param>
    /// <param name="scanned">The notes of the write's single scan.</param>
    public static async Task<IReadOnlyList<RelatedNote>> FindAsync(
        IRelatedNotes related,
        NotePath path,
        NoteMetadata metadata,
        string body,
        IReadOnlyList<ScannedNote> scanned,
        CancellationToken cancellationToken)
    {
        var linked = WikiLink.Extract(body)
            .Where(link => !link.IsInNote)
            .Select(link => link.TargetPath)
            .OfType<NotePath>()
            .ToHashSet();

        try
        {
            return await related.FindAsync(
                new RelatedNotesQuery(path, metadata.Title, metadata.Tags, metadata.Project, body, linked),
                scanned,
                MaxRelated,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // The note is already written: the suggestions are optional (spec 005).
        catch (Exception)
#pragma warning restore CA1031
        {
            return [];
        }
    }
}
