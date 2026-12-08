using Xunit;
using static Engrama.Infrastructure.Tests.Git.TemporaryRepository;

namespace Engrama.Infrastructure.Tests.Git;

/// <summary>
/// Changes environment variables of the whole process, so nothing else may run at the same time.
/// </summary>
[Collection(nameof(EnvironmentTests))]
[CollectionDefinition(nameof(EnvironmentTests), DisableParallelization = true)]
public class EnvironmentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ignores_git_variables_of_the_environment()
    {
        await using var other = await InitializedAsync();
        await using var repository = await InitializedAsync();
        Environment.SetEnvironmentVariable("GIT_DIR", Path.Combine(other.Root, ".git"));

        try
        {
            await repository.Notes.CreateAsync(PathOf("a.md"), "a", "A", Token);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GIT_DIR", null);
        }

        Assert.Equal("Add a.md\n", repository.Git("log", "--format=%s"));
    }
}
