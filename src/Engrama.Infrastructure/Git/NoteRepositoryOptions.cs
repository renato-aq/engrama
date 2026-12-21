namespace Engrama.Infrastructure.Git;

public sealed record NoteRepositoryOptions
{
    /// <summary>
    /// The root of the Git repository that holds the notes. A missing or empty folder is initialized.
    /// </summary>
    public required string Path { get; init; }

    public string AuthorName { get; init; } = "Engrama";

    public string AuthorEmail { get; init; } = "engrama@localhost";

    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The name of the knowledge base, or null for an unnamed one, which is not checked (ADR-009).
    /// </summary>
    public string? BaseName { get; init; }

    /// <summary>
    /// Whether the name may be recorded in a repository that has none yet. False when the path is the default
    /// folder rather than one set explicitly, so that a server started without its path cannot claim another
    /// base's folder (ADR-009).
    /// </summary>
    public bool CanRecordBaseName { get; init; } = true;
}
