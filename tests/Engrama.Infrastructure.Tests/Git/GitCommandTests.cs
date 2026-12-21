using Engrama.Infrastructure.Git;
using Xunit;

namespace Engrama.Infrastructure.Tests.Git;

// Git may exit without reading its standard input. With more input than a pipe holds, writing it then always
// fails with a broken pipe, which must not hide how git ended.
public class GitCommandTests
{
    private static readonly string _input = new('x', 1 << 20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failure_of_git_that_never_read_its_input_is_reported_as_git_failed()
    {
        await using var repository = await TemporaryRepository.InitializedAsync();
        var git = new GitCommand(repository.Root, new NoteRepositoryOptions { Path = repository.Root });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => git.RunAsync(["rev-parse", "--verify", "missing-branch"], _input, Token));

        Assert.Contains("`git rev-parse --verify missing-branch` failed with exit code 128", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_success_of_git_that_never_read_its_input_is_a_success()
    {
        await using var repository = await TemporaryRepository.InitializedAsync();
        var git = new GitCommand(repository.Root, new NoteRepositoryOptions { Path = repository.Root });

        var output = await git.RunAsync(["rev-parse", "--is-inside-work-tree"], _input, Token);

        Assert.Equal("true\n", output);
    }

    [Fact]
    public async Task Input_that_git_reads_still_reaches_it()
    {
        await using var repository = await TemporaryRepository.InitializedAsync();
        var git = new GitCommand(repository.Root, new NoteRepositoryOptions { Path = repository.Root });

        var hash = await git.RunAsync(["hash-object", "--stdin"], _input, Token);

        Assert.Equal((await git.RunAsync(["hash-object", "--stdin"], new string('x', 1 << 20), Token)), hash);
        Assert.Matches("^[0-9a-f]{40}\n$", hash);
    }
}
