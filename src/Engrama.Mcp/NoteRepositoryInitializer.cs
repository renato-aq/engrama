using Engrama.Infrastructure.Git;

namespace Engrama.Mcp;

/// <summary>
/// Checks the notes folder before the server accepts requests, so a wrong path stops the startup.
/// </summary>
internal sealed class NoteRepositoryInitializer(GitNoteRepository repository) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => repository.InitializeAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
