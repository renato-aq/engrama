namespace Engrama.Core.Notes;

/// <summary>
/// The Markdown files of a knowledge base. Every write is committed (ADR-001), and writes are serialized.
/// </summary>
public interface INoteRepository
{
    /// <summary>
    /// The paths of every note, in ordinal order. Hidden folders and symbolic links are skipped.
    /// </summary>
    Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Fails with <see cref="FailureKind.NotFound"/> when there is no note at the path.
    /// </summary>
    Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken);

    /// <summary>
    /// Writes and commits a new note. Fails with <see cref="FailureKind.Conflict"/> when the path is taken.
    /// </summary>
    /// <param name="title">The title of the note, recorded in the commit message.</param>
    Task<Result<StoredNote>> CreateAsync(
        NotePath path, string content, string title, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces and commits an existing note. Fails with <see cref="FailureKind.NotFound"/> when there is
    /// no note at the path, and with <see cref="FailureKind.Conflict"/> when its revision is no longer
    /// <paramref name="expectedRevision"/>.
    /// </summary>
    /// <param name="title">The title of the note, recorded in the commit message.</param>
    Task<Result<StoredNote>> UpdateAsync(
        NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken);
}
