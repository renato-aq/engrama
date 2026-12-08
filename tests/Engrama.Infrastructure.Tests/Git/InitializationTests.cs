using Xunit;

namespace Engrama.Infrastructure.Tests.Git;

public class InitializationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Creates_a_repository_in_a_missing_folder()
    {
        await using var repository = await TemporaryRepository.InitializedAsync();

        Assert.True(Directory.Exists(Path.Combine(repository.Root, ".git")));
    }

    [Fact]
    public async Task Creates_a_repository_in_an_empty_folder()
    {
        await using var repository = new TemporaryRepository();
        Directory.CreateDirectory(repository.Root);

        await repository.Notes.InitializeAsync(Token);

        Assert.True(Directory.Exists(Path.Combine(repository.Root, ".git")));
    }

    [Fact]
    public async Task Accepts_an_existing_repository()
    {
        await using var repository = await TemporaryRepository.InitializedAsync();
        repository.Write("a.md", "a");
        repository.Git("add", "a.md");
        repository.Git("commit", "--quiet", "-m", "User commit");

        await repository.Notes.InitializeAsync(Token);

        Assert.Equal("User commit\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Refuses_a_folder_with_files_that_is_not_a_repository()
    {
        await using var repository = new TemporaryRepository();
        repository.Write("a.md", "a");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.Notes.InitializeAsync(Token));

        Assert.Contains("is not a Git repository", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_a_folder_inside_another_repository()
    {
        await using var outer = await TemporaryRepository.InitializedAsync();
        outer.Write("notes/a.md", "a");
        var inner = new Engrama.Infrastructure.Git.GitNoteRepository(
            new() { Path = Path.Combine(outer.Root, "notes") });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => inner.InitializeAsync(Token));

        Assert.Contains("inside another Git repository", exception.Message, StringComparison.Ordinal);
        inner.Dispose();
    }
}
