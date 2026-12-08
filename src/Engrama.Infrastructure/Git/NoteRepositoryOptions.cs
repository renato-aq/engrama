namespace Engrama.Infrastructure.Git;

public sealed class NoteRepositoryOptions
{
    /// <summary>
    /// The root of the Git repository that holds the notes. A missing or empty folder is initialized.
    /// </summary>
    public required string Path { get; init; }

    public string AuthorName { get; init; } = "Engrama";

    public string AuthorEmail { get; init; } = "engrama@localhost";

    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(30);
}
