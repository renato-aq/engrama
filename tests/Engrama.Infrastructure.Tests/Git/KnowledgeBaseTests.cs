using Engrama.Core.Notes;
using Engrama.Infrastructure.Git;
using Xunit;
using static Engrama.Infrastructure.Tests.Git.TemporaryRepository;

namespace Engrama.Infrastructure.Tests.Git;

// ADR-009: one server per repository, and a repository that records the name of its knowledge base.
public class KnowledgeBaseTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_second_instance_on_the_same_folder_fails_and_names_it()
    {
        await using var repository = await InitializedAsync();
        using var second = repository.Open();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => second.InitializeAsync(Token));

        Assert.Contains(repository.Root, exception.Message, StringComparison.Ordinal);
        Assert.Contains("already used by another Engrama server", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Instances_on_different_folders_both_start()
    {
        await using var first = await InitializedAsync();
        await using var second = await InitializedAsync();

        (await first.Notes.CreateAsync(PathOf("notes/a.md"), "a", "A", Token)).Value();

        Assert.Empty(await second.Notes.ListAsync(Token));
    }

    [Fact]
    public async Task The_lock_is_released_when_the_first_instance_is_disposed()
    {
        await using var repository = await InitializedAsync();
        repository.Notes.Dispose();
        using var second = repository.Open();

        await second.InitializeAsync(Token);

        (await second.CreateAsync(PathOf("notes/a.md"), "a", "A", Token)).Value();
    }

    [Fact]
    public async Task The_first_named_instance_records_the_name_in_a_commit_of_its_own()
    {
        await using var repository = await InitializedAsync("personal");

        Assert.Equal(BaseNameFile.Content("personal"), repository.Read(BaseNameFile.FileName));
        Assert.Equal(
            "Add .engrama.yml\n\nKnowledge base: personal\n|Engrama <engrama@localhost>",
            repository.Git("log", "-1", "--format=%B|%an <%ae>").Trim());
        Assert.Equal(".engrama.yml\n", repository.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Empty(repository.Git("status", "--porcelain"));
        Assert.Equal("personal", BaseNameFile.Read(repository.Root));
    }

    [Fact]
    public async Task The_same_name_is_accepted_without_another_commit()
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        using var again = repository.Open("personal", canRecordBaseName: false);

        await again.InitializeAsync(Token);

        Assert.Equal("Add .engrama.yml\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Another_name_is_refused_with_both_names()
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        using var work = repository.Open("work");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => work.InitializeAsync(Token));

        Assert.Contains("belongs to the knowledge base `personal`", exception.Message, StringComparison.Ordinal);
        Assert.Contains("this server is the `work` base", exception.Message, StringComparison.Ordinal);
        Assert.Equal("personal", BaseNameFile.Read(repository.Root));
    }

    [Fact]
    public async Task An_unnamed_instance_starts_on_a_named_repository_and_records_nothing()
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        using var unnamed = repository.Open();

        await unnamed.InitializeAsync(Token);

        Assert.Equal("Add .engrama.yml\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task A_name_is_not_recorded_in_a_folder_that_was_not_set_explicitly()
    {
        await using var repository = await InitializedAsync();
        repository.Write("notes/work.md", "work");
        repository.Git("add", "notes/work.md");
        repository.Git("commit", "--quiet", "-m", "Work note");
        repository.Notes.Dispose();
        using var personal = repository.Open("personal", canRecordBaseName: false);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.Contains("Set Engrama:Notes:Path", exception.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(repository.Root, BaseNameFile.FileName)));
        Assert.Equal("Work note\n", repository.Git("log", "--format=%s"));
    }

    [Theory]
    [InlineData("base: Personal\n")]
    [InlineData("base: personal\nbase: work\n")]
    [InlineData("name: personal\n")]
    [InlineData("")]
    public async Task A_file_changed_by_hand_into_something_invalid_stops_the_start(string content)
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        repository.Write(BaseNameFile.FileName, content);
        using var again = repository.Open("personal");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => again.InitializeAsync(Token));

        Assert.Contains(BaseNameFile.FileName, exception.Message, StringComparison.Ordinal);
        Assert.Contains("git checkout", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comments_and_blank_lines_are_allowed_in_the_file()
    {
        await using var repository = await InitializedAsync();
        repository.Write(BaseNameFile.FileName, "# mine\n\n  base:  personal  \n");

        Assert.Equal("personal", BaseNameFile.Read(repository.Root));
    }

    [Fact]
    public async Task A_deleted_file_is_recorded_again()
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        repository.Git("rm", "--quiet", BaseNameFile.FileName);
        repository.Git("commit", "--quiet", "-m", "Remove it");
        using var again = repository.Open("personal");

        await again.InitializeAsync(Token);

        Assert.Equal("personal", BaseNameFile.Read(repository.Root));
        Assert.Equal("Add .engrama.yml\nRemove it\nAdd .engrama.yml\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task The_file_is_not_a_note_and_has_no_note_path()
    {
        await using var repository = await InitializedAsync("personal");

        Assert.Empty(await repository.Notes.ListAsync(Token));
        Assert.False(NotePath.Parse(BaseNameFile.FileName).TryGetValue(out _, out _));
    }
}
