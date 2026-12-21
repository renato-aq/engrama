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
        Assert.Empty(repository.Git("status", "--porcelain", "--ignored"));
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

    // M1: refusing after `git init` would leave an empty repository in the default folder.
    [Fact]
    public async Task A_name_that_cannot_be_recorded_creates_no_repository()
    {
        var root = Path.Combine(Path.GetTempPath(), "engrama-tests", Guid.NewGuid().ToString("N"));
        using var personal = new GitNoteRepository(new NoteRepositoryOptions { Path = root, BaseName = "personal", CanRecordBaseName = false });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.Contains("Set Engrama:Notes:Path", exception.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task A_name_that_cannot_be_recorded_leaves_an_empty_folder_empty()
    {
        await using var repository = new TemporaryRepository();
        Directory.CreateDirectory(repository.Root);
        using var personal = repository.Open("personal", canRecordBaseName: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.Empty(Directory.EnumerateFileSystemEntries(repository.Root));
    }

    // M2: the history still records the base, so an uncommitted deletion is restored, not recorded again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_uncommitted_deletion_of_the_file_is_restored_from_the_history(bool staged)
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        if (staged)
        {
            repository.Git("rm", "--quiet", BaseNameFile.FileName);
        }
        else
        {
            File.Delete(Path.Combine(repository.Root, BaseNameFile.FileName));
        }

        using var again = repository.Open("personal", canRecordBaseName: false);
        await again.InitializeAsync(Token);

        Assert.Equal(BaseNameFile.Content("personal"), repository.Read(BaseNameFile.FileName));
        Assert.Empty(repository.Git("status", "--porcelain"));
        Assert.Equal("Add .engrama.yml\n", repository.Git("log", "--format=%s"));
    }

    // Rule 6: a refused start changes nothing in another base's folder, not even the lock file.
    [Fact]
    public async Task A_refused_name_does_not_create_the_lock_file()
    {
        await using var repository = await InitializedAsync("work");
        repository.Notes.Dispose();
        var lockFile = Path.Combine(repository.Root, ".git", "engrama.lock");
        File.Delete(lockFile);
        using var personal = repository.Open("personal", canRecordBaseName: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.False(File.Exists(lockFile));
    }

    [Fact]
    public async Task An_uncommitted_deletion_still_protects_the_base_from_another_name()
    {
        await using var repository = await InitializedAsync("work");
        repository.Notes.Dispose();
        File.Delete(Path.Combine(repository.Root, BaseNameFile.FileName));
        using var personal = repository.Open("personal");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.Contains("belongs to the knowledge base `work`", exception.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(repository.Root, BaseNameFile.FileName)));
        Assert.Equal("Add .engrama.yml\n", repository.Git("log", "--format=%s"));
    }

    // L1: a file that is there but not committed, such as after a crash, is committed.
    [Fact]
    public async Task A_recorded_name_that_is_not_committed_yet_is_committed()
    {
        await using var repository = await InitializedAsync();
        repository.Write(BaseNameFile.FileName, BaseNameFile.Content("personal"));
        repository.Notes.Dispose();
        using var personal = repository.Open("personal", canRecordBaseName: false);

        await personal.InitializeAsync(Token);

        Assert.Equal("Add .engrama.yml\n", repository.Git("log", "--format=%s"));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_rename_by_hand_is_committed_by_the_server_of_the_new_name()
    {
        await using var repository = await InitializedAsync("personal");
        repository.Notes.Dispose();
        repository.Write(BaseNameFile.FileName, BaseNameFile.Content("private"));
        using var renamed = repository.Open("private");

        await renamed.InitializeAsync(Token);

        Assert.Equal("Update .engrama.yml\nAdd .engrama.yml\n", repository.Git("log", "--format=%s"));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task The_staged_changes_of_the_user_stay_out_of_the_commit_of_the_file()
    {
        await using var repository = await InitializedAsync();
        repository.Write("notes/draft.md", "draft");
        repository.Git("add", "notes/draft.md");
        repository.Notes.Dispose();
        using var personal = repository.Open("personal");

        await personal.InitializeAsync(Token);

        Assert.Equal(".engrama.yml\n", repository.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal("A  notes/draft.md\n", repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_file_that_is_a_symbolic_link_is_refused()
    {
        await using var repository = await InitializedAsync();
        repository.Write("elsewhere.yml", BaseNameFile.Content("personal"));
        File.CreateSymbolicLink(Path.Combine(repository.Root, BaseNameFile.FileName), Path.Combine(repository.Root, "elsewhere.yml"));
        repository.Notes.Dispose();
        using var personal = repository.Open("personal");

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => personal.InitializeAsync(Token));

        Assert.Contains("is a symbolic link", exception.Message, StringComparison.Ordinal);
    }

    // L4: the file is Engrama's own, so a .gitignore of the user does not stop it.
    [Fact]
    public async Task A_gitignore_that_ignores_dot_files_does_not_stop_the_recording()
    {
        await using var repository = await InitializedAsync();
        repository.Write(".gitignore", ".*\n");
        repository.Git("add", "-f", ".gitignore");
        repository.Git("commit", "--quiet", "-m", "Ignore dot files");
        repository.Notes.Dispose();
        using var personal = repository.Open("personal");

        await personal.InitializeAsync(Token);

        Assert.Equal(".engrama.yml\n", repository.Git("show", "--name-only", "--format=", "HEAD"));
    }

    // L2: a lock that cannot be taken for another reason says so, with the cause.
    [Fact]
    public async Task A_lock_that_cannot_be_taken_reports_the_cause()
    {
        await using var repository = await InitializedAsync();
        repository.Notes.Dispose();
        var lockFile = Path.Combine(repository.Root, ".git", "engrama.lock");
        File.Delete(lockFile);
        Directory.CreateDirectory(lockFile);
        using var second = repository.Open();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => second.InitializeAsync(Token));

        Assert.Contains($"Could not lock the notes folder {repository.Root}", exception.Message, StringComparison.Ordinal);
        Assert.NotNull(exception.InnerException);
        Assert.Contains(exception.InnerException.Message, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_file_is_not_a_note_and_has_no_note_path()
    {
        await using var repository = await InitializedAsync("personal");

        Assert.Empty(await repository.Notes.ListAsync(Token));
        Assert.False(NotePath.Parse(BaseNameFile.FileName).TryGetValue(out _, out _));
    }
}
