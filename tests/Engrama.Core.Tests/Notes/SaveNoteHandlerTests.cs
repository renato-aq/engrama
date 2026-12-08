using Engrama.Core.Notes;
using Engrama.Core.Notes.SaveNote;
using Engrama.Core.Tests.Fakes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class SaveNoteHandlerTests
{
    private readonly InMemoryNoteRepository _notes = new();
    private readonly SaveNoteHandler _handler;

    public SaveNoteHandlerTests()
    {
        _handler = new SaveNoteHandler(_notes, new FixedTimeProvider(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task Saves_general_knowledge_in_the_folder_of_its_type()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Restoring a PostgreSQL backup", "runbook", "## Steps\n", ["PostgreSQL"], null)));

        Assert.Equal("runbooks/restoring-a-postgresql-backup.md", saved.Path.Value);
        Assert.Equal(
            "---\ntitle: Restoring a PostgreSQL backup\ntype: runbook\ntags: [postgresql]\ncreated: 2026-12-08\n---\n\n## Steps\n",
            _notes.Notes[saved.Path.Value].Content);
        Assert.Equal(_notes.Notes[saved.Path.Value].Revision, saved.Revision);
    }

    [Fact]
    public async Task A_project_note_creates_the_project_named_after_its_title()
    {
        var saved = ResultAssert.Success(await SaveAsync(new("Payments Gateway", "project", "## Overview\n", null, null)));

        Assert.Equal("projects/payments-gateway/overview.md", saved.Path.Value);
        Assert.Contains("project: payments-gateway\n", _notes.Notes[saved.Path.Value].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_project_notes_in_the_folder_of_the_project()
    {
        _notes.Add("projects/payments-gateway/overview.md", "x");

        var saved = ResultAssert.Success(await SaveAsync(new("Deploy", "runbook", "Steps", null, "payments-gateway")));

        Assert.Equal("projects/payments-gateway/runbooks/deploy.md", saved.Path.Value);
    }

    [Fact]
    public async Task Refuses_an_unknown_project_and_lists_the_existing_ones()
    {
        _notes.Add("projects/payments-gateway/overview.md", "x");
        _notes.Add("projects/engrama/overview.md", "x");

        var result = await SaveAsync(new("Deploy", "runbook", "Steps", null, "payment-gateway"));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.NotFound, failure.Kind);
        Assert.Contains("`engrama`, `payments-gateway`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("type `project`", failure.Message, StringComparison.Ordinal);
        Assert.Equal(2, _notes.Notes.Count);
    }

    [Fact]
    public async Task A_taken_title_saves_nothing_and_explains_how_to_merge()
    {
        _notes.Add("runbooks/deploy.md", "old");

        var result = await SaveAsync(new("Deploy", "runbook", "new", null, null));

        Assert.False(result.TryGetValue(out _, out var failure));
        Assert.Equal(FailureKind.Conflict, failure.Kind);
        Assert.Contains("`runbooks/deploy.md`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`read_note`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("`update_note`", failure.Message, StringComparison.Ordinal);
        Assert.Contains("more specific title", failure.Message, StringComparison.Ordinal);
        Assert.Equal("old", _notes.Notes["runbooks/deploy.md"].Content);
    }

    [Fact]
    public async Task Reports_every_problem_at_once()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("日本語", "recipe", " ", null, null)));

        Assert.Contains("Latin letters", message, StringComparison.Ordinal);
        Assert.Contains("`type`", message, StringComparison.Ordinal);
        Assert.Contains("`body` is required", message, StringComparison.Ordinal);
        Assert.Empty(_notes.Notes);
    }

    [Fact]
    public async Task Refuses_a_project_note_with_another_project()
    {
        var message = ResultAssert.Invalid(await SaveAsync(new("Payments Gateway", "project", "x", null, "payments")));

        Assert.Contains("creates the project `payments-gateway`", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limits_the_length_of_the_body()
    {
        ResultAssert.Invalid(await SaveAsync(new("Big", "note", new string('a', SaveNoteHandler.MaxBodyLength + 1), null, null)));
    }

    private Task<Engrama.Core.Result<SavedNote>> SaveAsync(SaveNoteCommand command) =>
        _handler.HandleAsync(command, TestContext.Current.CancellationToken);
}
