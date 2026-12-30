using Engrama.Core;
using Engrama.Core.Notes.ListNotes;
using Engrama.Core.Notes.Related;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Notes.UpdateNote;
using Xunit;
using static Engrama.Infrastructure.Tests.Git.TemporaryRepository;

namespace Engrama.Infrastructure.Tests.Git;

public class GitNoteRepositoryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_writes_and_commits_the_note_as_engrama()
    {
        await using var repository = await InitializedAsync();

        var stored = (await repository.Notes.CreateAsync(PathOf("runbooks/deploy.md"), "Content\n", "Deploy", Token)).Value();

        Assert.Equal("Content\n", repository.Read("runbooks/deploy.md"));
        Assert.Equal(
            "Add runbooks/deploy.md\n\nDeploy\n|Engrama <engrama@localhost>|Engrama <engrama@localhost>",
            repository.Git("log", "-1", "--format=%B|%an <%ae>|%cn <%ce>").Trim());
        Assert.Equal("runbooks/deploy.md\n", repository.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Empty(repository.Git("status", "--porcelain"));
        Assert.Equal((await repository.Notes.ReadAsync(stored.Path, Token)).Value(), stored);
    }

    [Fact]
    public async Task Create_refuses_a_path_that_is_taken()
    {
        await using var repository = await InitializedAsync();
        repository.Write("notes/a.md", "User content");

        var failure = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "New", "A", Token)).Failure();

        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Equal("User content", repository.Read("notes/a.md"));
    }

    [Fact]
    public async Task Commits_leave_the_changes_of_the_user_alone()
    {
        await using var repository = await InitializedAsync();
        repository.Write("staged.md", "staged");
        repository.Git("add", "staged.md");
        repository.Write("unstaged.md", "unstaged");

        await repository.Notes.CreateAsync(PathOf("notes/a.md"), "a", "A", Token);

        Assert.Equal("notes/a.md\n", repository.Git("show", "--name-only", "--format=", "HEAD"));
        Assert.Equal("A  staged.md\n?? unstaged.md\n", repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Update_commits_the_new_content_when_the_revision_is_current()
    {
        await using var repository = await InitializedAsync();
        var created = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "v1", "A", Token)).Value();

        var updated = (await repository.Notes.UpdateAsync(created.Path, "v2", created.Revision, "A", Token)).Value();

        Assert.Equal("v2", repository.Read("notes/a.md"));
        Assert.NotEqual(created.Revision, updated.Revision);
        Assert.Equal("Update notes/a.md\nAdd notes/a.md\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Update_refuses_a_stale_revision()
    {
        await using var repository = await InitializedAsync();
        var created = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "v1", "A", Token)).Value();
        repository.Write("notes/a.md", "edited by the user");

        var failure = (await repository.Notes.UpdateAsync(created.Path, "v2", created.Revision, "A", Token)).Failure();

        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Equal("edited by the user", repository.Read("notes/a.md"));
    }

    [Fact]
    public async Task Update_of_a_missing_note_is_not_found()
    {
        await using var repository = await InitializedAsync();

        var failure = (await repository.Notes.UpdateAsync(PathOf("notes/a.md"), "v2", "0", "A", Token)).Failure();

        Assert.Equal(FailureKind.NotFound, failure.Kind);
    }

    [Fact]
    public async Task Update_commits_a_note_the_user_created_but_never_committed()
    {
        await using var repository = await InitializedAsync();
        repository.Write("notes/a.md", "draft");
        var read = (await repository.Notes.ReadAsync(PathOf("notes/a.md"), Token)).Value();

        await repository.Notes.UpdateAsync(read.Path, "final", read.Revision, "A", Token);

        Assert.Equal("Update notes/a.md\n", repository.Git("log", "--format=%s"));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Update_without_changes_creates_no_commit()
    {
        await using var repository = await InitializedAsync();
        var created = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "v1", "A", Token)).Value();

        await repository.Notes.UpdateAsync(created.Path, "v1", created.Revision, "A", Token);

        Assert.Equal("Add notes/a.md\n", repository.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task A_rejected_commit_undoes_the_new_note()
    {
        await using var repository = await InitializedAsync();
        RejectCommits(repository);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.Notes.CreateAsync(PathOf("notes/a.md"), "a", "A", Token));

        Assert.False(File.Exists(Path.Combine(repository.Root, "notes/a.md")));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task A_rejected_commit_restores_the_previous_content()
    {
        await using var repository = await InitializedAsync();
        var created = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "v1", "A", Token)).Value();
        RejectCommits(repository);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.Notes.UpdateAsync(created.Path, "v2", created.Revision, "A", Token));

        Assert.Equal("v1", repository.Read("notes/a.md"));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Concurrent_writes_are_serialized()
    {
        await using var repository = await InitializedAsync();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(
            index => repository.Notes.CreateAsync(PathOf($"notes/{index}.md"), $"{index}", $"{index}", Token)));

        Assert.Equal(20, repository.Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Read_of_a_missing_note_is_not_found()
    {
        await using var repository = await InitializedAsync();

        Assert.Equal(FailureKind.NotFound, (await repository.Notes.ReadAsync(PathOf("a.md"), Token)).Failure().Kind);
    }

    [Fact]
    public async Task Symbolic_links_are_never_followed()
    {
        await using var outside = new TemporaryRepository();
        Directory.CreateDirectory(outside.Root);
        outside.Write("secret.md", "secret");
        await using var repository = await InitializedAsync();
        Directory.CreateSymbolicLink(Path.Combine(repository.Root, "linked"), outside.Root);
        File.CreateSymbolicLink(Path.Combine(repository.Root, "file.md"), Path.Combine(outside.Root, "secret.md"));

        Assert.Equal(FailureKind.Invalid, (await repository.Notes.ReadAsync(PathOf("linked/secret.md"), Token)).Failure().Kind);
        Assert.Equal(FailureKind.Invalid, (await repository.Notes.ReadAsync(PathOf("file.md"), Token)).Failure().Kind);
        Assert.Equal(FailureKind.Invalid, (await repository.Notes.CreateAsync(PathOf("linked/new.md"), "x", "X", Token)).Failure().Kind);
        Assert.Empty(await repository.Notes.ListAsync(Token));
        Assert.False(File.Exists(Path.Combine(outside.Root, "new.md")));
    }

    [Fact]
    public async Task List_returns_every_note_outside_hidden_folders()
    {
        await using var repository = await InitializedAsync();
        repository.Write("b.md", "");
        repository.Write("a/c.md", "");
        repository.Write("a/b/d.md", "");
        repository.Write("a/readme.txt", "");
        repository.Write(".obsidian/e.md", "");
        repository.Write("a/.hidden.md", "");

        var paths = await repository.Notes.ListAsync(Token);

        Assert.Equal(["a/b/d.md", "a/c.md", "b.md"], paths.Select(path => path.Value));
    }

    // ADR-008: the commit holds the links by path, not as the assistant wrote them.
    [Fact]
    public async Task The_committed_note_holds_the_rewritten_links()
    {
        await using var repository = await InitializedAsync();
        var save = new SaveNoteHandler(repository.Notes, TimeProvider.System, new KeywordRelatedNotes());
        (await save.HandleAsync(new("Payments Gateway", "project", "## Overview", null, null), Token)).Value();

        var saved = (await save.HandleAsync(new("Card refunds", "note", "See [[payments gateway#Links]].", null, null), Token)).Value();
        var committed = repository.Git("show", $"HEAD:{saved.Path}");
        var updated = (await new UpdateNoteHandler(repository.Notes, new KeywordRelatedNotes()).HandleAsync(
            new(saved.Path.Value, committed.Replace("See", "See [[Card refunds]] and", StringComparison.Ordinal), saved.Revision), Token)).Value();

        Assert.EndsWith("See [[projects/payments-gateway/overview-payments-gateway#Links|Payments Gateway]].\n", committed, StringComparison.Ordinal);
        Assert.EndsWith(
            "See [[notes/card-refunds|Card refunds]] and [[projects/payments-gateway/overview-payments-gateway#Links|Payments Gateway]].\n",
            repository.Git("show", $"HEAD:{saved.Path}"),
            StringComparison.Ordinal);
        Assert.Equal(updated.Revision, (await repository.Notes.ReadAsync(saved.Path, Token)).Value().Revision);
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    // ADR-010: the committed overview says what kind of project it is.
    [Fact]
    public async Task Goal_projects_are_committed_with_their_kind_and_listed_by_it()
    {
        await using var repository = await InitializedAsync();
        var save = new SaveNoteHandler(repository.Notes, TimeProvider.System, new KeywordRelatedNotes(), new Engrama.Core.Notes.NoteDefaults(Engrama.Core.Notes.ProjectKind.Goal));

        (await save.HandleAsync(new("Run a marathon", "project", "## Goal", null, null), Token)).Value();
        (await save.HandleAsync(new("Shoes", "note", "x", null, "run-a-marathon"), Token)).Value();
        (await save.HandleAsync(new("Engrama", "project", "## Overview", null, null, null, "software"), Token)).Value();

        var goals = (await new ListNotesHandler(repository.Notes).HandleAsync(new(null, null, null, null, null, null, "goal"), Token)).Value();

        Assert.Contains("\nkind: goal\n", repository.Git("show", "HEAD~2:projects/run-a-marathon/overview-run-a-marathon.md"), StringComparison.Ordinal);
        Assert.Contains("\nkind: software\n", repository.Git("show", "HEAD:projects/engrama/overview-engrama.md"), StringComparison.Ordinal);
        Assert.Equal(
            ["projects/run-a-marathon/notes/shoes.md", "projects/run-a-marathon/overview-run-a-marathon.md"],
            goals.Notes.Select(note => note.Path.Value));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task References_are_committed_in_their_folder_with_and_without_a_project()
    {
        await using var repository = await InitializedAsync();
        var save = new SaveNoteHandler(repository.Notes, TimeProvider.System, new KeywordRelatedNotes());

        (await save.HandleAsync(new("dirf", "project", "## Overview", null, null), Token)).Value();
        (await save.HandleAsync(new("DirfApp front-end architecture", "reference", "## Summary", null, "dirf"), Token)).Value();
        (await save.HandleAsync(new("OAuth 2.0 authorization code flow", "reference", "## Summary", null, null), Token)).Value();

        var references = (await new ListNotesHandler(repository.Notes).HandleAsync(new(null, "reference", null, null, null), Token)).Value();

        Assert.Equal(
            ["projects/dirf/references/dirfapp-front-end-architecture.md", "references/oauth-2-0-authorization-code-flow.md"],
            references.Notes.Select(note => note.Path.Value));
        Assert.Equal(
            "Add references/oauth-2-0-authorization-code-flow.md\n"
            + "Add projects/dirf/references/dirfapp-front-end-architecture.md\n"
            + "Add projects/dirf/overview-dirf.md\n",
            repository.Git("log", "--format=%s"));
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    [Fact]
    public async Task Plans_and_specs_are_committed_in_nested_folders_and_listed_together()
    {
        await using var repository = await InitializedAsync();
        var save = new SaveNoteHandler(repository.Notes, TimeProvider.System, new KeywordRelatedNotes());

        (await save.HandleAsync(new("dirf", "project", "## Overview", null, null), Token)).Value();
        (await save.HandleAsync(new("Migração para EF Core", "plan", "## Goal", null, "dirf"), Token)).Value();
        (await save.HandleAsync(new("001 Criar o DbContext", "spec", "## Goal", null, "dirf", "migracao-para-ef-core"), Token)).Value();
        (await save.HandleAsync(new("000 Preparar a solução", "spec", "## Goal", null, "dirf", "migracao-para-ef-core"), Token)).Value();
        var missing = (await save.HandleAsync(new("001 Other", "spec", "## Goal", null, null, "migracao-para-ef-core"), Token)).Failure();

        var plan = (await new ListNotesHandler(repository.Notes).HandleAsync(new(null, null, null, "dirf", null, "migracao-para-ef-core"), Token)).Value();

        Assert.Equal(
            [
                "projects/dirf/plans/migracao-para-ef-core/plan.md",
                "projects/dirf/plans/migracao-para-ef-core/specs/000-preparar-a-solucao.md",
                "projects/dirf/plans/migracao-para-ef-core/specs/001-criar-o-dbcontext.md",
            ],
            plan.Notes.Select(note => note.Path.Value));
        Assert.Equal(
            "Add projects/dirf/plans/migracao-para-ef-core/specs/000-preparar-a-solucao.md\n"
            + "Add projects/dirf/plans/migracao-para-ef-core/specs/001-criar-o-dbcontext.md\n"
            + "Add projects/dirf/plans/migracao-para-ef-core/plan.md\n"
            + "Add projects/dirf/overview-dirf.md\n",
            repository.Git("log", "--format=%s"));
        Assert.Equal(FailureKind.NotFound, missing.Kind);
        Assert.Empty(repository.Git("status", "--porcelain"));
    }

    // A message larger than a pipe buffer cannot be written before git, stopped by the hook, exits without
    // reading it: the broken pipe of the CI failure, every time instead of by chance.
    [Fact]
    public async Task A_rejected_commit_with_a_message_git_never_reads_fails_as_git_and_restores_the_note()
    {
        await using var repository = await InitializedAsync();
        var created = (await repository.Notes.CreateAsync(PathOf("notes/a.md"), "v1", "A", Token)).Value();
        RejectCommits(repository);
        var title = new string('a', 1 << 20);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.Notes.UpdateAsync(created.Path, "v2", created.Revision, title, Token));

        Assert.Contains("failed with exit code 1", exception.Message, StringComparison.Ordinal);
        Assert.Equal("v1", repository.Read("notes/a.md"));
    }

    private static void RejectCommits(TemporaryRepository repository)
    {
        var hook = Path.Combine(repository.Root, ".git", "hooks", "pre-commit");
        File.WriteAllText(hook, "#!/bin/sh\nexit 1\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
